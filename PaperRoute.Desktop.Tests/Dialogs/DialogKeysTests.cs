using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Modal.DeleteManuscript;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels.Board.CardActions;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Dialogs;

// The keys of every window and question that is still a window of its own
// (#435, build 20, SMALLGAPS; item 56 of the migration plan), as the old dialogs
// had them: every button has an access key, unique in its window and pressed
// by Alt with its letter (on a Mac too, where Option with a letter types
// another character), and is named without the mark; one button is
// Enter's, never one that deletes, discards or restores; one is Esc's.
//
// A window where a word is typed first (DELETE, RESTORE) has no button for
// Enter: today's Delete Manuscript window has none either
// (DeleteManuscriptForm.vb:123; KeyboardAccessTests.vb:43-52, which this test
// follows), and Enter in the box would cancel after the word was typed.
//
// The one test finds the windows itself, so a later one cannot forget the
// rules: a new Window class needs its row here, a new member of
// IPageInteractions or IWindowDialogs is asked for its window, and every
// question built in the sources is read from them.
[TestClass]
public sealed partial class DialogKeysTests : StorageCheckedTests
{
    // The windows with rules of their own: the main window is the pages'.
    private static readonly Type[] s_notDialogs = [typeof(MainWindow)];

    // Asks before it removes or replaces something, by its caption's name.
    [GeneratedRegex("Delete|Remove|Discard|Clear|Replace|Restore")]
    private static partial Regex Removes();

    [GeneratedRegex(@"(?:new\s+(?<type>WindowQuestion|AskedQuestion)|(?<type>WindowQuestion)\s+\w+\s*(?:\{[^}]*\})?\s*=\s*new)\s*\(")]
    private static partial Regex Asked();

    [TestMethod]
    public void EveryWindowAndQuestionHasItsKeys()
    {
        List<string> problems = [];
        int windows = 0;

        // Every window class, in each form it has.
        Dictionary<Type, (string Name, Func<Window> Make, bool Typed)[]> forms = Forms();
        foreach (Type type in typeof(MainWindow).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Window)) && !type.IsAbstract && !s_notDialogs.Contains(type)))
        {
            if (!forms.TryGetValue(type, out (string Name, Func<Window> Make, bool Typed)[]? shown))
            {
                problems.Add($"{type.Name}: a window this test does not know. Give it a row in {nameof(Forms)}.");
                continue;
            }

            foreach ((string name, Func<Window> make, bool typed) in shown)
            {
                windows++;
                problems.AddRange(Check($"{type.Name}, {name}", make, typed, confirms: false));
            }
        }

        // Every question a page or the shell asks through its own member.
        foreach (Type asker in new[] { typeof(IPageInteractions), typeof(IWindowDialogs) })
        {
            foreach (MethodInfo member in asker.GetMethods())
            {
                if (member.Name.StartsWith("Choose", StringComparison.Ordinal) || member.Name.StartsWith("Open", StringComparison.Ordinal))
                {
                    continue; // The system's own picker, or its launcher.
                }

                bool confirms = member.Name.StartsWith("Confirm", StringComparison.Ordinal);
                if (!confirms && !member.Name.StartsWith("Ask", StringComparison.Ordinal))
                {
                    problems.Add($"{asker.Name}.{member.Name}: neither Ask or Confirm (a window) nor Choose or Open (the system's).");
                    continue;
                }

                windows++;
                problems.AddRange(CheckAsked(asker, member, confirms));
            }
        }

        // Every question's own words, read from the sources that build it.
        List<(string Where, string Caption, string[] Labels, int Default, int Cancel)> questions = [.. Questions(problems)];
        Assert.IsGreaterThanOrEqualTo(13, questions.Count, "The search of the sources found too few questions: " + string.Join(Environment.NewLine, problems));
        foreach ((string where, string caption, string[] labels, int enter, int esc) in questions)
        {
            windows++;
            problems.AddRange(Check(
                where,
                () => new QuestionWindow(new AskedQuestion(caption, "The question?", [.. labels.Select(label => new QuestionChoice(label))], enter, esc)),
                typed: false,
                confirms: Removes().IsMatch(caption)));
        }

        Assert.IsEmpty(problems, $"{problems.Count} problem(s) in {windows} windows:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    // The two windows a person meets when something went wrong, by the
    // letters the guide gives (troubleshooting.md).
    [TestMethod]
    public void TheErrorWindowsHaveTheGuidesLetters()
    {
        Assert.AreEqual("K C D F", Letters(() => Error(canKeepWorking: true)));
        Assert.AreEqual("C D F", Letters(() => Error(canKeepWorking: false)));
        Assert.AreEqual("G U R D F C", Letters(() => Failure(offers: true)));
        Assert.AreEqual("G D F C", Letters(() => Failure(offers: false)));
        Assert.AreEqual("G U R D F O", Letters(Recovered));
    }

    private static Dictionary<Type, (string Name, Func<Window> Make, bool Typed)[]> Forms() => new()
    {
        [typeof(StartupMessageWindow)] = [("the message", () => new StartupMessageWindow("A sentence."), false)],
        [typeof(UnexpectedErrorWindow)] =
        [
            ("over the window", () => Error(canKeepWorking: true), false),
            ("with no window to go back to", () => Error(canKeepWorking: false), false),
        ],
        [typeof(StartupFailureWindow)] =
        [
            ("with both offers", () => Failure(offers: true), false),
            ("with none", () => Failure(offers: false), false),
            ("once a save is in place", Recovered, false),
        ],
        [typeof(RestoreConfirmationWindow)] =
        [
            ("before start-up", () => new RestoreConfirmationWindow(new RestoreConfirmationViewModel(Backup())), false),
            ("with RESTORE typed first", () => new RestoreConfirmationWindow(new RestoreConfirmationViewModel(Backup(), 3) { TypedText = "RESTORE" }), true),
        ],
        [typeof(DeleteManuscriptWindow)] =
        [
            ("as it opens", () => new DeleteManuscriptWindow(new DeleteManuscriptViewModel("A title")), true),
            ("with DELETE typed", () => new DeleteManuscriptWindow(new DeleteManuscriptViewModel("A title") { TypedText = DeleteManuscriptViewModel.Word }), true),
        ],
        [typeof(QuestionWindow)] =
        [
            ("the question before a close", () => new QuestionWindow(new AskedQuestion(
                SaveAgainQuestion.Question.Caption,
                SaveAgainQuestion.Question.Text,
                [.. SaveAgainQuestion.Question.Choices.Select(choice => new QuestionChoice(choice))],
                SaveAgainQuestion.Question.DefaultChoice,
                SaveAgainQuestion.Question.CancelChoice)), false),
        ],
    };

    private static UnexpectedErrorWindow Error(bool canKeepWorking) => new(
        new UnexpectedErrorViewModel(new InvalidOperationException("The probe broke."), true, Path.Combine("data-root", "logs"), canKeepWorking, "9.9.9", new DateTime(2026, 12, 25, 9, 0, 0)),
        new RecordingOpenActions());

    private static StartupFailureWindow Failure(bool offers) => new(
        new StartupFailureViewModel(
            offers ? StartupFailureSurfaces.DamagedMarker() : StartupFailureSurfaces.DamagedMarker().WithoutOffers(),
            () => new FakeStartupRecovery(),
            new RecordingStartupQuestions()),
        new RecordingOpenActions());

    private static StartupFailureWindow Recovered()
    {
        var model = new StartupFailureViewModel(StartupFailureSurfaces.DamagedMarker(), () => new FakeStartupRecovery(), new RecordingStartupQuestions());
        model.UsePreviousSave();
        Assert.IsTrue(model.Recovered, "The stand-in put the previous save in place.");
        return new StartupFailureWindow(model, new RecordingOpenActions());
    }

    private static BackupInspection Backup() => new() { ManuscriptCount = 7, SubmissionCount = 12, ManagedFileCount = 9, AppVersion = "1.0.1" };

    // One form of a window: its rules read as shown, then each button that
    // is on pressed by its letter in a window made afresh.
    private static List<string> Check(string where, Func<Window> make, bool typed, bool confirms)
    {
        (List<string> problems, List<(string Name, char Letter)> press) = Headless.Run(() =>
        {
            Window window = Show(make);
            (List<string> found, List<(string, char)> keys) = Read(where, window, typed, confirms);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return (found, keys);
        });

        // The character comes with the key as a PC's keyboard sends it, and
        // as a Mac's does, where Option with a letter types another one.
        foreach (((string name, char letter), string symbol) in press.SelectMany(key => new[] { (key, char.ToLowerInvariant(key.Letter).ToString()), (key, "\u2202") }))
        {
            string? pressed = Headless.Run(() =>
            {
                // The question window answers a letter itself, by the index of
                // its choice, so it is asked as a dialog and its answer read.
                Window window = make();
                var owner = new Window { Width = 800, Height = 600 };
                owner.Show();
                Task<object?> answer = window.ShowDialog<object?>(owner);
                Dispatcher.UIThread.RunJobs();
                List<Button> buttons = window is QuestionWindow ? Buttons(window) : [];
                string? clicked = null;
                window.AddHandler(Button.ClickEvent, (_, e) => clicked ??= (e.Source as Button)?.Name ?? NameOf(e.Source as Button), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
                window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
                window.KeyPress(Enum.Parse<Key>(letter.ToString()), RawInputModifiers.Alt, Enum.Parse<PhysicalKey>(letter.ToString()), symbol);
                Dispatcher.UIThread.RunJobs();
                if (buttons.Count > 0 && answer is { IsCompletedSuccessfully: true, Result: int chosen })
                {
                    clicked = NameOf(buttons[chosen]);
                }

                window.Close();
                owner.Close();
                Dispatcher.UIThread.RunJobs();
                return clicked;
            });
            if (pressed != name)
            {
                problems.Add($"{where}: Alt+{letter}, typing {symbol}, pressed {pressed ?? "nothing"}, not {name}.");
            }
        }

        return problems;
    }

    private static (List<string> Problems, List<(string Name, char Letter)> Keys) Read(string where, Window window, bool typed, bool confirms)
    {
        List<string> problems = [];
        List<(string Name, char Letter)> keys = [];
        List<Button> buttons = Buttons(window);
        if (buttons.Count == 0)
        {
            problems.Add($"{where}: no button.");
        }

        var taken = new Dictionary<char, string>();
        foreach (Button button in buttons)
        {
            string name = NameOf(button);
            char letter = LetterOf(button);
            if (letter == '\0')
            {
                problems.Add($"{where}: {name} has no access key.");
            }
            else if (!taken.TryAdd(letter, name))
            {
                problems.Add($"{where}: {name} and {taken[letter]} share the access key {letter}.");
            }
            else if (button.IsEffectivelyEnabled)
            {
                keys.Add((button.Name ?? name, letter));
            }

            string label = LabelOf(button).Replace("_", string.Empty, StringComparison.Ordinal);
            if (name != label)
            {
                problems.Add($"{where}: the button that shows \"{label}\" is read as \"{name}\".");
            }
        }

        List<Button> enter = [.. buttons.Where(button => button.IsDefault)];
        List<Button> esc = [.. buttons.Where(button => button.IsCancel)];
        if (enter.Count != (typed ? 0 : 1))
        {
            problems.Add($"{where}: {enter.Count} default buttons ({string.Join(", ", enter.Select(NameOf))}), not {(typed ? "none, as a word is typed first" : "one")}.");
        }

        if (esc.Count != 1)
        {
            problems.Add($"{where}: {esc.Count} cancel buttons, not one.");
        }

        if (enter.Count == 1 && (enter[0].Classes.Contains("danger") || Removes().IsMatch(NameOf(enter[0])) || (confirms && !enter[0].IsCancel)))
        {
            problems.Add($"{where}: Enter presses {NameOf(enter[0])}, which deletes, discards or replaces.");
        }

        return (problems, keys);
    }

    // The member's own window, asked for over a plain owner, read and closed.
    private static List<string> CheckAsked(Type asker, MethodInfo member, bool confirms) => Headless.Run(() =>
    {
        var content = new TextBox();
        var owner = new Window { Width = 800, Height = 600, Content = content };
        owner.Show();
        Dispatcher.UIThread.RunJobs();
        string where = $"{asker.Name}.{member.Name}";
        try
        {
            // The page's questions as its view makes them: the class is the view's own.
            object target = asker == typeof(IPageInteractions)
                ? Activator.CreateInstance(typeof(ManuscriptPageView).Assembly.GetType("PaperRoute.Desktop.ManuscriptPage.WindowQuestions", throwOnError: true)!, content)!
                : new WindowDialogs(owner);
            object?[] arguments = [.. member.GetParameters().Select(parameter => Argument(where, parameter.ParameterType))];
            var answer = (Task)member.Invoke(target, arguments)!;
            Dispatcher.UIThread.RunJobs();
            if (owner.OwnedWindows.SingleOrDefault() is not { } window)
            {
                return [$"{where}: no window showed."];
            }

            bool typed = window.GetVisualDescendants().OfType<TextBox>().Any(box => box.IsEffectivelyVisible);
            List<string> problems = Read(where, window, typed, confirms).Problems;
            window.Close();
            Assert.IsTrue(BoardWindow.WaitFor(() => answer.IsCompleted, TimeSpan.FromSeconds(10)), $"{where} did not answer once its window closed.");
            return problems;
        }
        finally
        {
            owner.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static object Argument(string where, Type type) =>
        type == typeof(string) ? "The words?"
        : type == typeof(WindowQuestion) ? SaveAgainQuestion.Question
        : type == typeof(RestoreConfirmationViewModel) ? new RestoreConfirmationViewModel(Backup(), 3)
        : throw new AssertFailedException($"{where} takes a {type.Name}: give this test one.");

    // Every question the sources build: its caption as written, its choices,
    // Enter's and Esc's. The question windows' own two files build theirs
    // from what they are given, which CheckAsked walks.
    private static IEnumerable<(string Where, string Caption, string[] Labels, int Default, int Cancel)> Questions(List<string> problems)
    {
        string root = ReleaseMatrix.RepositoryRoot();
        List<string> files =
        [
            .. new[] { "PaperRoute.Desktop", "PaperRoute.ViewModels" }
                .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
                .Where(path => !Regex.IsMatch(Path.GetRelativePath(root, path), @"[\\/](obj|bin)[\\/]")),
        ];
        Dictionary<string, string> sources = files.ToDictionary(path => path, File.ReadAllText, StringComparer.Ordinal);
        foreach ((string path, string text) in sources)
        {
            string file = Path.GetFileName(path);
            foreach (Match match in Asked().Matches(text))
            {
                string where = $"{file}, line {text.AsSpan(0, match.Index).Count('\n') + 1}";
                if (match.Groups["type"].Value == nameof(AskedQuestion))
                {
                    if (file is not ("WindowQuestions.cs" or "WindowDialogs.cs"))
                    {
                        problems.Add($"{where}: a question asked past WindowQuestions and WindowDialogs, which this test walks.");
                    }

                    continue;
                }

                if (file == "SaveAgainQuestion.cs")
                {
                    continue; // Read as it is, from its own property (Forms).
                }

                List<string> given = Arguments(text, match.Index + match.Length);
                string[]? labels = given.Count == 5 ? Labels(given[2], text, sources) : null;
                if (labels is null || !int.TryParse(given[3], out int enter) || !int.TryParse(given[4], out int esc))
                {
                    problems.Add($"{where}: this test cannot read the question's choices, Enter's and Esc's from \"{string.Join(" ; ", given)}\".");
                    continue;
                }

                yield return (where, given[0], labels, enter, esc);
            }
        }
    }

    // The arguments of a call from after its opening bracket, split at its
    // own commas.
    private static List<string> Arguments(string text, int start)
    {
        List<string> found = [];
        int depth = 0;
        bool quoted = false;
        int from = start;
        for (int index = start; index < text.Length; index++)
        {
            char at = text[index];
            if (at == '"' && text[index - 1] != '\\')
            {
                quoted = !quoted;
            }
            else if (quoted)
            {
                continue;
            }
            else if (at is '(' or '[' or '{')
            {
                depth++;
            }
            else if (at is ')' or ']' or '}' && depth-- == 0)
            {
                found.Add(text[from..index].Trim());
                return found;
            }
            else if (at == ',' && depth == 0)
            {
                found.Add(text[from..index].Trim());
                from = index + 1;
            }
        }

        return found;
    }

    // The labels a list of choices holds: written in place, constants by
    // name, or a list by its name and its class.
    private static string[]? Labels(string choices, string text, Dictionary<string, string> sources)
    {
        if (!choices.StartsWith('['))
        {
            string[] name = choices.Split('.');
            string source = name.Length == 2 && sources.FirstOrDefault(pair => Path.GetFileName(pair.Key) == name[0] + ".cs") is { Value: { } named } ? named : text;
            Match list = Regex.Match(source, @"\b" + Regex.Escape(name[^1]) + @"\b\s*(?:\{[^}]*\})?\s*=\s*(\[[^\]]*\])");
            return list.Success ? Labels(list.Groups[1].Value, source, sources) : null;
        }

        List<string> labels = [];
        foreach (string item in choices[1..^1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] name = item.Split('.');
            string source = name.Length == 2 && sources.FirstOrDefault(pair => Path.GetFileName(pair.Key) == name[0] + ".cs") is { Value: { } named } ? named : text;
            Match literal = item.StartsWith('"') ? Regex.Match(item, "^\"([^\"]*)\"$") : Regex.Match(source, @"\bconst string " + Regex.Escape(name[^1]) + "\\s*=\\s*\"([^\"]*)\"");
            if (!literal.Success)
            {
                return null;
            }

            labels.Add(literal.Groups[1].Value);
        }

        return [.. labels];
    }

    private static string Letters(Func<Window> make) => Headless.Run(() =>
    {
        Window window = Show(make);
        string letters = string.Join(' ', Buttons(window).Select(LetterOf));
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return letters;
    });

    private static Window Show(Func<Window> make)
    {
        Window window = make();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // The window's own buttons, on or off, not its frame's.
    private static List<Button> Buttons(Window window) =>
        window.Content is Control content
            ? [.. content.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && button.TemplatedParent is null)]
            : [];

    private static string NameOf(Button? button) => button is null ? string.Empty : AutomationProperties.GetName(button) ?? string.Empty;

    // The label as the button draws it: an access text's, its mark included.
    private static string LabelOf(Button button) =>
        button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(block => !string.IsNullOrEmpty(block.Text))?.Text ?? string.Empty;

    // The letter Alt presses the button with: only an access text has one.
    private static char LetterOf(Button button) =>
        button.GetVisualDescendants().OfType<AccessText>().FirstOrDefault() is { Text: { } text } && text.IndexOf('_', StringComparison.Ordinal) is int at and >= 0 && at + 1 < text.Length
            ? char.ToUpperInvariant(text[at + 1])
            : '\0';
}
