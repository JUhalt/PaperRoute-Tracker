namespace PaperRoute.ViewModels.Startup;

// The steps of start-up (start-up design 2.4), one member each, which
// StartupSequence calls in today's order (Program.vb:31-90). The name in each
// comment is the step's record name: the tests' FakeStartupSteps records it
// when the step is called, so the tests read the order from the calls
// themselves, never from source text. The real steps are
// DesktopStartupSteps (build 6, I3), which Program.Main runs.
//
// A step keeps what it finds for the steps after it (the command line, the
// session, the hold). The sequence is given only what it decides with: the
// kind of start, the data root and whether this copy holds it.
public interface IStartupSteps
{
    // 0 "openssl" (issue #509): true when this is Linux and the system has no
    // OpenSSL library that the bundled .NET runtime can load, which would end
    // the process with no word of PaperRoute's at the first use of
    // cryptography (single instance's id, the key store). False on Windows
    // and macOS, which do not use OpenSSL, and whenever the answer is not
    // known. It uses no cryptography and calls nothing in the core
    // (OpenSslProbe, in DesktopStartupSteps).
    bool LacksOpenSsl();

    // 1 "options": reads the command line and keeps it for the later steps.
    // It calls nothing in the core. Null refuses the command line: the step
    // has said why on standard error, and no other step runs.
    StartupMode? ReadOptions(IReadOnlyList<string> args);

    // 1b "answer": a mode that only answers and starts nothing, such as
    // "--where-check" (DesktopStartupSteps): its exit code, after it has
    // written its answer; null for every other start, which goes on to step
    // 2. It runs before any session, root or hold, so it creates nothing.
    int? AnswerWithoutStarting() => null;

    // 2 "platform": registers the system's own services, such as stored keys,
    // before anything could read a key (Program.vb:44).
    void RegisterPlatform();

    // 3 "session": starts the example's session, a check mode's, or the
    // session a plain start gets (Program.vb:49-50); which library a plain
    // start opens is the start-up design's question 4, not this step's.
    // Before any data root is found, so the session decides where every
    // root lies.
    void BeginSession();

    // 4 "data-root": finds the data root, once. It throws when the system
    // names no home folder (StorageEnvironment.UserFolder off Windows).
    string FindDataRoot();

    // 5 "error-reports": hooks the error reports to the process's unhandled
    // errors and to faulted tasks nobody awaited (Program.vb:56-62).
    void HookErrorReports();

    // 6 "single-instance": takes this copy's hold on the library at the data
    // root. Null when another copy holds it. Disposing the hold releases it.
    // A failure to take or test the hold throws: it is never read as another
    // copy holding the library. (The Unix form still reads an IOException
    // other than a missing folder, a missing file or a too-long path as held
    // elsewhere, until the single-instance follow-up of I1's review, I1-8.)
    IDisposable? TryHold(string dataRoot);

    // 6 "ask-to-come-forward": asks the copy that holds the library to bring
    // its window forward, waiting no longer than the limit. False when it
    // could not be reached.
    bool AskToComeForward(string dataRoot, TimeSpan limit);

    // 7 "avalonia": runs the app with its windows, and returns the process's
    // exit code when the app ends.
    int RunApp();

    // The end, "end-session": ends the session that step 3 began, which
    // deletes the example's folder (Program.vb:88-90). Safe to call when
    // step 3 began nothing or failed partway.
    void EndSession();

    // "no-window-message": tells the person, before any window can exist,
    // why PaperRoute stops (map:377): the system's message box (user32
    // MessageBoxW) on Windows, the same words on standard error on Linux and
    // macOS (NoWindowMessages, in DesktopStartupSteps). Its tests show the
    // form each system gets without opening a box: a child process on Linux
    // and macOS whose data-root step fails, with exit code 1 and the exact
    // sentence on standard error, and a test that the Windows form is the
    // box. The sequence's own tests show only that the step is called with
    // the text.
    void NoWindowMessage(string text);
}

// What kind of start the command line asked for: a person's start, or a
// check mode, which runs a fixed task with no person and exits with a code.
public enum StartupMode
{
    Person,
    Check,
}
