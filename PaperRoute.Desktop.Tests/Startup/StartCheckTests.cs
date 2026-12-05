using System.Text.Json;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup;

// The start check's hold action in this process (start-up design 2.4b, build
// 6 I3), over the in-memory single instance: what ends the hold, and what the
// record says. Each case has one cause only, set before the hold waits (a
// request that came before Listen is delivered at Listen, a stop already
// asked for, a limit of zero), so no case races another. The real processes
// are StartProcessTests'.
[TestClass]
public sealed class StartCheckTests
{
    private string _folder = string.Empty;

    [TestInitialize]
    public void MakeFolder()
    {
        _folder = Path.Combine(AssemblySetup.StorageRoot, "start-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TestMethod]
    public void TheHoldEndsWhenAnotherCopyAsksItToComeForward()
    {
        var instances = new FakeSingleInstance();
        string root = Path.Combine(_folder, "home", "current-data");
        using IInstanceHold hold = instances.TryHold(root)!;
        Assert.IsTrue(instances.AskToComeForward(root, TimeSpan.FromSeconds(1)), "The fake did not take the request.");
        string record = Path.Combine(_folder, "hold.json");
        using var output = new RecordWatcher(record);

        int exit = StartCheck.Hold(hold, record, TimeSpan.FromMinutes(10), CancellationToken.None, output, Scrubber());

        Assert.AreEqual(0, exit);
        Assert.AreEqual(StartCheck.HoldingLine + Environment.NewLine, output.ToString(), "The hold says it holds, once, and nothing else.");
        Assert.IsNotNull(output.RecordWhenHolding, "No record was there when the hold said it holds.");
        AssertRecord(output.RecordWhenHolding, "holding", null, "The record written when the hold is taken");
        AssertRecord(File.ReadAllText(record), "ended", StartCheck.CameForward, "The record written at the end");
        Assert.IsFalse(File.Exists(record + ".part"), "A part file was left beside the record.");
    }

    [TestMethod]
    public void TheHoldEndsOnSigterm()
    {
        var instances = new FakeSingleInstance();
        using IInstanceHold hold = instances.TryHold(Path.Combine(_folder, "home", "current-data"))!;
        string record = Path.Combine(_folder, "hold.json");
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        int exit = StartCheck.Hold(hold, record, TimeSpan.FromMinutes(10), stop.Token, TextWriter.Null, Scrubber());

        Assert.AreEqual(0, exit);
        AssertRecord(File.ReadAllText(record), "ended", StartCheck.Sigterm, "The record of a hold that a SIGTERM ended");
    }

    [TestMethod]
    public void TheHoldEndsAtItsLimit()
    {
        var instances = new FakeSingleInstance();
        using IInstanceHold hold = instances.TryHold(Path.Combine(_folder, "home", "current-data"))!;
        string record = Path.Combine(_folder, "hold.json");

        int exit = StartCheck.Hold(hold, record, TimeSpan.Zero, CancellationToken.None, TextWriter.Null, Scrubber());

        Assert.AreEqual(0, exit);
        AssertRecord(File.ReadAllText(record), "ended", StartCheck.TimeLimit, "The record of a hold nothing ended");
        Assert.AreEqual(TimeSpan.FromSeconds(60), StartCheck.HoldLimit, "The start check holds 60 s when nothing ends it (design 2.4b).");
    }

    // Build 6 / A1: the replacement of a restart says what it runs from, in
    // the restart record's words, so CI can show that a restart from the
    // AppImage or the app bundle started its replacement from there too. A
    // plain hold's record says nothing of it.
    [TestMethod]
    public void AReplacementsRecordSaysWhatItRunsFrom()
    {
        var instances = new FakeSingleInstance();
        using IInstanceHold hold = instances.TryHold(Path.Combine(_folder, "home", "current-data"))!;
        string record = Path.Combine(_folder, "restart.replacement.json");

        int exit = StartCheck.Hold(hold, record, TimeSpan.Zero, CancellationToken.None, TextWriter.Null, Scrubber(), StartCheckAction.Restart, restartedBy: 4321);

        Assert.AreEqual(0, exit);
        RelaunchTarget own = RelaunchTarget.ForThisProcess();
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(record)))
        {
            JsonElement root = document.RootElement;
            Assert.AreEqual("restart", root.GetProperty("action").GetString());
            Assert.AreEqual(4321, root.GetProperty("restartedBy").GetInt32());
            Assert.AreEqual(own.Source, root.GetProperty("startedFrom").GetString(), "The replacement does not say what it runs from.");
            Assert.AreEqual(own.ProgramFile is { } program ? RelaunchTarget.FileNameOf(program) : null, root.GetProperty("program").GetString(),
                "The replacement does not name the file it runs from.");
        }

        // A hold listens once, so the plain hold takes a hold of its own.
        using IInstanceHold plainHold = new FakeSingleInstance().TryHold(Path.Combine(_folder, "home", "current-data"))!;
        string plain = Path.Combine(_folder, "hold.json");
        Assert.AreEqual(0, StartCheck.Hold(plainHold, plain, TimeSpan.Zero, CancellationToken.None, TextWriter.Null, Scrubber()));
        using JsonDocument plainRecord = JsonDocument.Parse(File.ReadAllText(plain));
        Assert.IsFalse(plainRecord.RootElement.TryGetProperty("startedFrom", out _), "A plain hold's record says what it runs from.");
    }

    [TestMethod]
    public void TheRecordNeverReplacesAFile()
    {
        string record = Path.Combine(_folder, "hold.json");
        Assert.IsNull(StartCheck.RefusalFor(record), "A new file in a folder that exists was refused.");

        File.WriteAllText(record, "{}");
        string? refusal = StartCheck.RefusalFor(record);
        Assert.IsNotNull(refusal, "A file that exists was accepted as the record.");
        StringAssert.Contains(refusal, "does not replace a file");
        Assert.IsNotNull(StartCheck.RefusalFor(Path.Combine(_folder, "hold.txt")), "A record that is not JSON was accepted.");
        Assert.IsNotNull(StartCheck.RefusalFor(Path.Combine(_folder, "missing", "hold.json")), "A record in a folder that does not exist was accepted.");
    }

    // A refused path is answered in this mode's words, with an example file
    // named after this mode, not the platform check's.
    [TestMethod]
    public void ARefusedRecordPathNamesTheStartChecksOwnExample()
    {
        string example = OperatingSystem.IsWindows() ? @"C:\Checks\start-check.json" : "/tmp/start-check.json";
        Assert.AreEqual($"\"--start-check\" needs the full path of the JSON file to write, such as {example}.", StartCheck.RefusalFor("hold.json"));
    }

    // The data root is written with the home folder taken out.
    private static void AssertRecord(string json, string state, string? endedBy, string what)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Assert.AreEqual(StartCheck.Mode, root.GetProperty("mode").GetString(), what);
        Assert.AreEqual(1, root.GetProperty("formatVersion").GetInt32(), what);
        Assert.AreEqual("hold", root.GetProperty("action").GetString(), what);
        Assert.AreEqual(state, root.GetProperty("state").GetString(), what);
        Assert.AreEqual(endedBy, root.GetProperty("endedBy").GetString(), what);
        Assert.AreEqual(Path.Combine(PrivacyScrubber.HomeFolder, "current-data"), root.GetProperty("dataRoot").GetString(),
            $"{what} names the home folder.");
    }

    private PrivacyScrubber Scrubber() => new(null, null, Path.Combine(_folder, "home"), null, null);

    // Standard output for the hold, which reads the record at the moment the
    // hold says it holds.
    private sealed class RecordWatcher(string record) : StringWriter
    {
        public string? RecordWhenHolding { get; private set; }

        public override void WriteLine(string? value)
        {
            if (value == StartCheck.HoldingLine && File.Exists(record))
            {
                RecordWhenHolding = File.ReadAllText(record);
            }

            base.WriteLine(value);
        }
    }
}
