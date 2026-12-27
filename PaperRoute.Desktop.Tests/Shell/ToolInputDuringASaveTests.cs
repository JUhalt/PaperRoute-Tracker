using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.Versions;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.Shell;

// What a dictation or accessibility tool sets in a check box, a choice, a
// drop-down list, a number box or a date box, through their automation peers,
// while the library saves (#636): refused as a click is, so that nothing
// appears which the save's end takes away. The text boxes' own test is in
// LibrarySaveWindowTests.
[TestClass]
public sealed class ToolInputDuringASaveTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialToolInput-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Each row acts on the open version editor during the held save, by the
    // tool's own way in, and changes nothing the editor shows or holds; no
    // control is greyed and the keyboard stays. After the save each acts.
    [TestMethod]
    public void WhatAToolSetsDuringASaveIsRefused()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        (string[] during, string[] after, string end) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, paper.Id, VersionsSection.SectionKey));
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("EditDetails"));
            CheckBox track = window.Part<CheckBox>("TrackRoundBox");
            track.IsChecked = true;
            window.Part<NumericUpDown>("RoundBox").Value = 2;
            Dispatcher.UIThread.RunJobs();
            (string Name, Action Act)[] rows = Rows(window);
            Assert.IsTrue(window.Part<TextBox>("LabelBox").Focus(NavigationMethod.Tab), "The label box took no keyboard.");
            Dispatcher.UIThread.RunJobs();

            string[] Run()
            {
                var changed = new List<string>();
                foreach ((string name, Action act) in rows)
                {
                    string before = State(window);
                    object? keyboard = window.Focused;
                    act();
                    Dispatcher.UIThread.RunJobs();
                    string now = State(window);
                    if (now != before)
                    {
                        changed.Add($"{name}: {before} -> {now}");
                    }

                    if (window.Board.Shell.IsWindowHeld && !ReferenceEquals(window.Focused, keyboard))
                    {
                        changed.Add($"{name}: the keyboard went to {window.FocusedId}");
                    }
                }

                return changed.ToArray();
            }

            string start = State(window);
            string[] held = [];
            Held(window.Board, session, () => held = Run());
            string saved = State(window);
            return (held, Run(), saved == start ? string.Empty : $"{start} -> {saved}");
        });

        Assert.HasCount(0, during, string.Join(Environment.NewLine, during));
        Assert.AreEqual(string.Empty, end, "The save's end changed the editor.");
        Assert.HasCount(8, after, string.Join(Environment.NewLine, after));
    }

    // The same on the page's own type list while the page itself saves (Ctrl+S):
    // a tool's choice stayed on the page there and was counted as saved, so
    // closing the window asked nothing.
    [TestMethod]
    public void NothingAToolSetIsLostWhenAPageSaveEnds()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        string[] facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            ComboBox type = window.Part<ComboBox>("TypeBox");
            var facts = new List<string>();
            void Fact(string when)
            {
                Dispatcher.UIThread.RunJobs();
                facts.Add($"{when}: {PageWindow.Shown(type)}");
            }

            window.TypeInTitle(" (typed)");
            Fact("before");
            using (var work = new HeldWork(session))
            {
                window.Press(Key.S, RawInputModifiers.Control);
                work.WaitUntilHeld();
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(window.Board.Shell.IsWindowHeld, "The window is not held while the page saves.");
                type.SelectedIndex = (type.SelectedIndex + 1) % type.ItemCount;
                Fact("during");
                work.Release();
                window.WaitForSave();
                window.Settle();
            }

            Fact("after");
            facts.Add($"unsaved {window.Page.HasUnsavedWork}");
            return facts.ToArray();
        });

        string kept = facts[0]["before: ".Length..];
        CollectionAssert.AreEqual(new[] { facts[0], "during: " + kept, "after: " + kept, "unsaved False" }, facts, string.Join(Environment.NewLine, facts));
    }

    // A list bound by its row or by its row's place is as good as new after a
    // refused choice: it shows its own row's words, tells its page nothing,
    // and the very row that was refused can be chosen after the save. A tool
    // that takes the choice away is refused too.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARefusedChoiceCanBeMadeAfterTheSave(bool byRow)
    {
        using DiskLibrarySession session = OpenExample();
        string[] facts = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var page = new PageOfInputs();
            ComboBox list = page.Show(board, byRow);
            var facts = new List<string>();
            void Fact(string when)
            {
                Dispatcher.UIThread.RunJobs();
                facts.Add($"{when}: shows {PageWindow.Shown(list)}, row {list.SelectedItem} at {list.SelectedIndex}, page {(byRow ? page.Row : page.Place)}, told {page.Told}");
            }

            Held(board, session, () =>
            {
                list.SelectedIndex = 1;
                Fact("during");
                list.SelectedIndex = 1;
                Fact("again");
                list.SelectedIndex = -1;
                Fact("nothing");
            });
            Fact("saved");
            list.SelectedIndex = 1;
            Fact("after");
            return facts.ToArray();
        });

        string kept = $"shows a, row a at 0, page {(byRow ? "a" : "0")}, told 0";
        CollectionAssert.AreEqual(
            new[] { "during: " + kept, "again: " + kept, "nothing: " + kept, "saved: " + kept, $"after: shows b, row b at 1, page {(byRow ? "b" : "1")}, told 1" },
            facts,
            string.Join(Environment.NewLine, facts));
    }

    // What the page itself sets in its inputs while the library saves, and
    // the lists it fills anew, end as they do with no save running.
    [TestMethod]
    public void WhatThePageSetsDuringASaveStays()
    {
        using DiskLibrarySession session = OpenExample();
        (string[] free, string[] held) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            string[] free = PageOfInputs.SetByThePage(board);
            string[] held = [];
            Held(board, session, () => held = PageOfInputs.SetByThePage(board));
            return (free, held);
        });

        CollectionAssert.AreEqual(free, held, $"FREE{Environment.NewLine}{string.Join(Environment.NewLine, free)}{Environment.NewLine}HELD{Environment.NewLine}{string.Join(Environment.NewLine, held)}");
        Assert.AreEqual("set: text new, check True, number 9 \"9\", date 2026-02-03, list c, page new True 9 2026-02-03 c", held[0]);
        StringAssert.EndsWith(held[^1], "list y, page new True 9 2026-02-03 y");
    }

    // Runs body while a save of the library is held on its worker.
    private static void Held(BoardWindow board, DiskLibrarySession session, Action body)
    {
        using var work = new HeldWork(session);
        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None);
        work.WaitUntilHeld();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(board.Shell.IsWindowHeld, "The window is not held while the library saves.");
        body();
        work.Release();
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, PageWindow.Limit), "The save did not end once released.");
        Dispatcher.UIThread.RunJobs();
    }

    // A small page of the test's own, shown over the window's.
    private sealed class PageOfInputs : INotifyPropertyChanged
    {
        private readonly Dictionary<string, object?> _values = new()
        {
            [nameof(Rows)] = new[] { "a", "b", "c" }, [nameof(Row)] = "a", [nameof(Place)] = 0,
            [nameof(Text)] = "old", [nameof(Check)] = false, [nameof(Number)] = 1m, [nameof(Date)] = null,
        };

        public event PropertyChangedEventHandler? PropertyChanged;

        // How often the page was given another row or place.
        public int Told { get; private set; }

        public object? Rows { get => Get(); set => Set(value); }

        public object? Row { get => Get(); set => Set(value); }

        public int Place { get => (int)Get()!; set => Set(value); }

        public string? Text { get => (string?)Get(); set => Set(value); }

        public bool? Check { get => (bool?)Get(); set => Set(value); }

        public decimal? Number { get => (decimal?)Get(); set => Set(value); }

        public DateTime? Date { get => (DateTime?)Get(); set => Set(value); }

        public ComboBox Show(BoardWindow board, bool byRow)
        {
            var list = new ComboBox { DataContext = this };
            list.Bind(ItemsControl.ItemsSourceProperty, new ReflectionBinding(nameof(Rows)));
            list.Bind(byRow ? SelectingItemsControl.SelectedItemProperty : SelectingItemsControl.SelectedIndexProperty, TwoWay(byRow ? nameof(Row) : nameof(Place)));
            Over(board).Children.Add(list);
            Dispatcher.UIThread.RunJobs();
            return list;
        }

        public static string[] SetByThePage(BoardWindow board)
        {
            var page = new PageOfInputs();
            ComboBox list = page.Show(board, byRow: true);
            var text = new TextBox { DataContext = page };
            text.Bind(TextBox.TextProperty, TwoWay(nameof(Text)));
            var check = new CheckBox { DataContext = page };
            check.Bind(ToggleButton.IsCheckedProperty, TwoWay(nameof(Check)));
            var number = new NumericUpDown { DataContext = page };
            number.Bind(NumericUpDown.ValueProperty, TwoWay(nameof(Number)));
            var date = new TypedDateBox { DataContext = page };
            date.Bind(CalendarDatePicker.SelectedDateProperty, TwoWay(nameof(Date)));
            Over(board).Children.AddRange([text, check, number, date]);
            Dispatcher.UIThread.RunJobs();
            var facts = new List<string>();
            void Fact(string name)
            {
                Dispatcher.UIThread.RunJobs();
                facts.Add(FormattableString.Invariant($"{name}: text {text.Text}, check {check.IsChecked}, number {number.Value} \"{Field(number).Text}\", date {date.SelectedDate:yyyy-MM-dd}, list {PageWindow.Shown(list)}, page {page.Text} {page.Check} {page.Number} {page.Date:yyyy-MM-dd} {page.Row}"));
            }

            (page.Text, page.Check, page.Number, page.Date, page.Row) = ("new", true, 9m, new DateTime(2026, 2, 3), "c");
            Fact("set");
            page.Rows = new[] { "c", "d" };
            Fact("other rows, the chosen among them");
            page.Rows = new[] { "x", "y" };
            Fact("other rows");
            var rows = new ObservableCollection<string>(["x", "y"]);
            page.Rows = rows;
            page.Row = "y";
            Fact("rows that change");
            rows.Clear();
            rows.Add("a");
            rows.Add("y");
            page.Row = "y";
            Fact("filled anew");
            Over(board).Children.Clear();
            return facts.ToArray();
        }

        private static Panel Over(BoardWindow board) => OverlayLayer.GetOverlayLayer(board.Window)!;

        private static ReflectionBinding TwoWay(string name) => new(name) { Mode = BindingMode.TwoWay };

        private object? Get([CallerMemberName] string name = "") => _values[name];

        private void Set(object? value, [CallerMemberName] string name = "")
        {
            if (Equals(_values[name], value))
            {
                return;
            }

            _values[name] = value;
            Told += name is nameof(Row) or nameof(Place) ? 1 : 0;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
    private static (string Name, Action Act)[] Rows(PageWindow window)
    {
        CheckBox track = window.Part<CheckBox>("TrackRoundBox");
        RadioButton linked = window.Part<RadioButton>("LinkedChoice");
        ComboBox decision = window.Part<ComboBox>("DecisionBox");
        NumericUpDown round = window.Part<NumericUpDown>("RoundBox");
        CalendarDatePicker date = window.Part<CalendarDatePicker>("DateBox");
        return
        [
            ("a choice in the drop-down list", () => ChooseAnother(decision)),
            ("a number as a value", () => SetNumber(round)),
            ("a number as text", () => Tool<IValueProvider>(Field(round)).SetValue("7")),
            ("the number's arrow", () => Tool<IInvokeProvider>(round.GetVisualDescendants().OfType<RepeatButton>().First(arrow => arrow.IsEffectivelyEnabled)).Invoke()),
            // The toolkit's day buttons do nothing for a tool: the date itself.
            ("a date", () => date.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, new DateTime(2026, 7, 17))),
            ("a date as text", () => Tool<IValueProvider>(Field(date)).SetValue(new DateTime(2026, 2, 3).ToShortDateString())),
            ("a check box", () => Tool<IToggleProvider>(track).Toggle()),
            ("a choice of three", () => Choose(linked)),
        ];
    }

    private static string State(PageWindow window)
    {
        CheckBox track = window.Part<CheckBox>("TrackRoundBox");
        ComboBox decision = window.Part<ComboBox>("DecisionBox");
        NumericUpDown round = window.Part<NumericUpDown>("RoundBox");
        CalendarDatePicker date = window.Part<CalendarDatePicker>("DateBox");
        string choices = string.Concat(new[] { "ManagedChoice", "LinkedChoice", "MetadataChoice" }.Select(name => window.Part<RadioButton>(name).IsChecked == true ? "1" : "0"));
        object editor = track.DataContext!;
        string page = string.Join(",", new[] { "TracksRevisionRound", "IsManagedCopyChosen", "IsLinkedFileChosen", "IsMetadataOnlyChosen", "SelectedDecision", "RevisionRound", "VersionDate" }
            .Select(name => Convert.ToString(editor.GetType().GetProperty(name)!.GetValue(editor), System.Globalization.CultureInfo.InvariantCulture)));
        return $"[track {track.IsChecked}, choices {choices}, decision {decision.SelectedIndex} {PageWindow.Shown(decision)}, round {round.Value} \"{Field(round).Text}\", date {date.SelectedDate:yyyy-MM-dd} \"{Field(date).Text}\", greyed {!track.IsEffectivelyEnabled || !decision.IsEffectivelyEnabled || !date.IsEffectivelyEnabled}, page {page}]";
    }

    private static T Tool<T>(Control control)
        where T : class =>
        ControlAutomationPeer.CreatePeerForElement(control).GetProvider<T>()
        ?? throw new AssertFailedException($"{control.GetType().Name} {control.Name} has no {typeof(T).Name}.");

    private static TextBox Field(Control box) =>
        box.GetVisualDescendants().OfType<TextBox>().First(field => field.Name == "PART_TextBox");

    // Opens the list, chooses the row after the chosen one, and closes it.
    private static void ChooseAnother(ComboBox list)
    {
        IExpandCollapseProvider tool = Tool<IExpandCollapseProvider>(list);
        tool.Expand();
        Dispatcher.UIThread.RunJobs();
        int other = (list.SelectedIndex + 1) % list.ItemCount;
        Tool<ISelectionItemProvider>(list.ContainerFromIndex(other) ?? throw new AssertFailedException("The open list has no such row.")).Select();
        Dispatcher.UIThread.RunJobs();
        tool.Collapse();
    }

    private static void SetNumber(NumericUpDown box)
    {
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(box);
        if (peer.GetProvider<IRangeValueProvider>() is { } range)
        {
            range.SetValue(5);
        }
        else
        {
            Tool<IValueProvider>(box).SetValue("5");
        }
    }

    private static void Choose(RadioButton choice)
    {
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(choice);
        if (peer.GetProvider<ISelectionItemProvider>() is { } item)
        {
            item.Select();
        }
        else
        {
            Tool<IToggleProvider>(choice).Toggle();
        }
    }

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        return session;
    }
}
