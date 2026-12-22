using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Tests.DateBoxes;

// The text of a date box and the date behind it (Shared/TypedDate), and the
// rule both sides read a date by (DateRule): the toolkit's own, in the
// system's format (#427, build 12, DATEBOXES).
[TestClass]
public sealed class TypedDateTests
{
    private static readonly DateTime s_opened = new(2026, 11, 20);

    private DateTime? _date;

    private int _changes;

    [TestMethod]
    public void TypedTextCountsBeforeItIsTaken()
    {
        TypedDate typed = Make();
        Assert.IsFalse(typed.DiffersFrom(s_opened));
        typed.Type(DateRule.Write(new DateTime(2027, 3, 5)));
        Assert.IsTrue(typed.DiffersFrom(s_opened));
        Assert.AreEqual(s_opened, _date, "Typing alone does not give the date.");
        Assert.AreEqual(new DateTime(2027, 3, 5), typed.Value);
        Assert.AreEqual(1, _changes);
        Assert.IsTrue(typed.TakeOrAsk());
        Assert.AreEqual(new DateTime(2027, 3, 5), _date);
        Assert.IsNull(typed.Text);
        Assert.IsFalse(typed.HasProblem);
    }

    [TestMethod]
    public void TextThatIsNoDateIsRefusedAndKept()
    {
        TypedDate typed = Make();
        int asked = 0;
        typed.FocusRequested += (_, _) => asked++;
        typed.Type("2/31/2027 or so");
        Assert.IsTrue(typed.IsRefused);
        Assert.IsTrue(typed.DiffersFrom(s_opened));
        Assert.IsFalse(typed.HasProblem, "Nothing is said while a person types.");
        Assert.IsFalse(typed.TakeOrAsk());
        Assert.AreEqual("2/31/2027 or so", typed.Text);
        Assert.AreEqual(s_opened, _date);
        StringAssert.StartsWith(typed.Problem, TypedDate.PleaseEnter);
        Assert.AreEqual(1, asked);
        Assert.IsTrue(typed.TakeFocusWanted());
        Assert.IsFalse(typed.TakeFocusWanted());
        typed.Type("2/28/2027");
        Assert.IsFalse(typed.HasProblem, "The message goes as the text changes.");
    }

    [TestMethod]
    public void AnEmptyBoxIsADateOnlyWhereItMayBe()
    {
        TypedDate must = Make();
        must.Type(string.Empty);
        Assert.IsTrue(must.IsRefused);
        Assert.IsFalse(must.Take());

        TypedDate may = Make(mayBeEmpty: true);
        may.Type(string.Empty);
        Assert.IsFalse(may.IsRefused);
        Assert.IsTrue(may.Take());
        Assert.IsNull(_date);
    }

    [TestMethod]
    public void ADroppedTextLeavesTheDate()
    {
        TypedDate typed = Make();
        int dropped = 0;
        typed.Dropped += (_, _) => dropped++;
        typed.Drop();
        Assert.AreEqual(0, dropped, "Nothing typed, nothing dropped.");
        typed.Type("soon");
        typed.ShowProblem();
        typed.Drop();
        Assert.AreEqual(1, dropped);
        Assert.IsNull(typed.Text);
        Assert.IsFalse(typed.HasProblem);
        Assert.IsFalse(typed.DiffersFrom(s_opened));
    }

    // The box itself, in each system's format, writes and reads what the
    // rule does: the day first, and a calendar other than the Gregorian.
    [TestMethod]
    [DataRow("en-US")]
    [DataRow("en-GB")]
    [DataRow("de-DE")]
    [DataRow("ja-JP")]
    [DataRow("th-TH")]
    [DataRow("ar-SA")]
    [DataRow("fa-IR")]
    public void TheRuleIsTheToolkitsOwn(string culture) => Headless.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            foreach (CalendarDatePickerFormat format in new[] { CalendarDatePickerFormat.Short, CalendarDatePickerFormat.Long })
            {
                var date = new DateTime(2027, 3, 5);
                var box = new CalendarDatePicker { SelectedDateFormat = format, SelectedDate = s_opened };
                var other = new TextBox();
                var window = new Window { Content = new StackPanel { Children = { box, other } }, Width = 400, Height = 200 };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                bool isLong = format == CalendarDatePickerFormat.Long;
                Assert.AreEqual(DateRule.Write(s_opened, isLong), box.Text, $"{culture}, {format}: how a date is written.");

                TextBox field = box.GetVisualDescendants().OfType<TextBox>().First();
                field.Focus();
                field.Text = DateRule.Write(date);
                other.Focus();
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(date, box.SelectedDate?.Date, $"{culture}, {format}: how {DateRule.Write(date)} is read.");
                Assert.IsTrue(DateRule.TryRead(DateRule.Write(date), out DateTime read));
                Assert.AreEqual(date, read);
                Assert.IsFalse(DateRule.TryRead("soon", out _));
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });

    // The shared box has the toolkit's look, and showing it types nothing.
    [TestMethod]
    public void TheSharedBoxLooksAsTheToolkits() => Headless.Run(() =>
    {
        var box = new TypedDateBox { Typed = Make(), SelectedDate = s_opened };
        var window = new Window { Content = box, Width = 400, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.AreEqual(DateRule.Write(s_opened), box.Text);
        Assert.IsTrue(box.GetVisualDescendants().OfType<TextBox>().Any(), "The toolkit's own look is not applied.");
        Assert.AreEqual(0, _changes, "Showing the box is a change.");
        window.Close();
        Dispatcher.UIThread.RunJobs();
    });

    private TypedDate Make(bool mayBeEmpty = false)
    {
        _date = s_opened;
        return new TypedDate(() => _date, date => _date = date, () => _changes++, mayBeEmpty);
    }
}
