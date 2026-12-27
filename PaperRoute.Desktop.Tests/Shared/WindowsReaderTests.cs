using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Styles;

namespace PaperRoute.Desktop.Tests.Shared;

// A line that no reader asked for yet is given to Windows before it speaks
// (#442). Avalonia's own node hears an element's changes from the moment it is
// made, so the stand-in here listens to the peer in the same way.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class WindowsReaderTests
{
    // Read from Avalonia's library itself, which every system's build carries.
    [TestMethod]
    public void AvaloniaStillHasWhatMakesTheNode() =>
        Assert.IsNotNull(WindowsReader.Find(),
            "Avalonia's UI Automation library has changed: NVDA hears no status line or search result until this is mended (WindowsReader).");

    [TestMethod]
    public void ItIsOffOutsideTheAppOnWindows() => Assert.IsNull(Headless.Run(() => WindowsReader.Make));

    [TestMethod]
    public void EachLineIsHeardFromItsFirstWords()
    {
        List<string> without = Headless.Run(() => Heard(on: false));
        List<string> with = Headless.Run(() => Heard(on: true));

        Assert.IsEmpty(without, "The stand-in hears lines without the mend, so this test shows nothing.");
        CollectionAssert.AreEquivalent(new[] { "2 manuscripts.", "Journals", "Saved locally" }, with, string.Join(" | ", with));
    }

    [TestMethod]
    public void AFailureTurnsItOffAndNothingElse()
    {
        (bool on, string? said) = Headless.Run(() =>
        {
            var line = new TextBlock { Text = "Still here" };
            WindowsReader.Make = _ => throw new InvalidOperationException("Made up");
            try
            {
                WindowsReader.IsAboutToHear(line);
                return (WindowsReader.Make is not null, line.Text);
            }
            finally
            {
                WindowsReader.Make = null;
            }
        });

        Assert.IsFalse(on);
        Assert.AreEqual("Still here", said);
    }

    // What a reader hears that asked for no element: a line made for readers,
    // the window's voice and the status line.
    private static List<string> Heard(bool on)
    {
        var heard = new List<string>();
        var nodes = new HashSet<AutomationPeer>();
        var found = new SpokenText();
        var status = new StatusLine();
        AutomationProperties.SetLiveSetting(found, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var voice = new WindowVoice { SaysLines = true };
        var window = new Window { Width = 300, Height = 200, Content = new StackPanel { Children = { found, status, voice } } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            WindowsReader.Make = on ? Node : null;
            found.Text = "2 manuscripts.";
            voice.Say("Journals");
            status.Text = "Saved locally";
            Dispatcher.UIThread.RunJobs();
            if (on)
            {
                BoardWindow.WaitFor(() => heard.Count >= 3, TimeSpan.FromSeconds(20));
            }

            return heard;
        }
        finally
        {
            WindowsReader.Make = null;
            window.Close();
        }

        void Node(AutomationPeer peer)
        {
            if (nodes.Add(peer))
            {
                peer.PropertyChanged += (_, e) =>
                {
                    if (e.Property == AutomationElementIdentifiers.NameProperty && peer.GetLiveSetting() != AutomationLiveSetting.Off
                        && peer.GetName() is { Length: > 0 } name)
                    {
                        heard.Add(name);
                    }
                };
            }
        }
    }
}
