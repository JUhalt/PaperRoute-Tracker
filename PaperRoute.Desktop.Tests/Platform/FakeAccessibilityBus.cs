using System.Collections;
using System.Reflection;
using System.Threading.Channels;
using Avalonia.Automation.Peers;
using Avalonia.Threading;

namespace PaperRoute.Desktop.Tests.Platform;

// Avalonia's own AT-SPI server on a bus that is not there: what it sends is
// kept, and its call to the desktop is answered. So what a Linux screen reader
// would be sent can be checked on every system. All of it is internal to
// Avalonia, so it is reached by name; only the tests depend on these names.
internal sealed class FakeAccessibilityBus
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const string AtSpi = "Avalonia.FreeDesktop.AtSpi.";
    private static readonly Assembly s_library = Assembly.Load("Avalonia.FreeDesktop.AtSpi");

    private readonly object _connection;
    private readonly FakeWire _wire;
    private uint _calls;

    // Call it on the interface's thread, as the platform starts its server.
    public FakeAccessibilityBus()
    {
        _wire = FakeWire.Make(s_library);
        Type connection = Library("Avalonia.DBus.DBusConnection");
        _connection = connection.GetConstructors().Single(made => made.GetParameters().Length == 2).Invoke([_wire, null]);
        Server = Activator.CreateInstance(Library(AtSpi + "AtSpiServer"))!;
        Set(Server, "_a11yConnection", _connection);
        Set(Server, "_uniqueName", FakeWire.Name);
        Set(Server, "_syncContext", new AvaloniaSynchronizationContext(Dispatcher.UIThread, DispatcherPriority.Default));
        Set(Server, "_appRoot", New(AtSpi + "ApplicationAtSpiNode", "Example app"));
        Until((Task)Call(Server, "BuildAndRegisterAppRootAsync")!);
    }

    public object Server { get; }

    // How many messages of any kind have gone out.
    public int SentCount => _wire.Sent().Count;

    // As the server is while no screen reader asks for events.
    public void StopListening()
    {
        object tracker = New(AtSpi + "AtSpiRegistryEventTracker", _connection);
        tracker.GetType().GetProperty("HasEventListeners", Any)!.SetValue(tracker, false);
        Set(Server, "_registryTracker", tracker);
    }

    // As the library ends its server when the reader is turned off.
    public void Stop() => Until(((ValueTask)Call(Server, "DisposeAsync")!).AsTask());

    // Takes the window in and waits until the desktop knows of the application.
    public void AddWindow(AutomationPeer window)
    {
        Call(Server, "AddWindow", window);
        Assert.IsTrue(BoardWindow.WaitFor(() => Equals(Get(Server, "_isEmbedded"), true), TimeSpan.FromSeconds(30)), "The desktop knows of the application.");
    }

    // Each signal so far: its name, what it says and the element it is of. The
    // connection sends in order on a thread of its own, so its answer to a
    // question comes after them.
    public IReadOnlyList<string> Signals()
    {
        Until((Task)Call(_connection, "GetUniqueNameAsync")!);
        var nodes = (IDictionary)Get(Server, "_nodesByPath")!;
        return [.. _wire.Sent().Where(message => $"{Get(message, "Type")}" == "Signal").Select(message =>
        {
            object[] body = [.. (IEnumerable<object>)Get(message, "Body")!];
            object? node = nodes[$"{Get(message, "Path")}"];
            string element = node is null ? "the application" : ((AutomationPeer)Get(node, "Peer")!).GetName();
            string[] said = [$"{Get(message, "Member")}", $"{body[0]}", $"{body[1]}", Get(body[3], "Value") is string text ? $"'{text}'" : string.Empty];
            return $"{string.Join(' ', said.Where(part => part.Length > 0))} of {element}";
        })];
    }

    // Reads a property of the application's object as a screen reader does.
    public string ReadOfApplication(string property)
    {
        Type message = Library("Avalonia.DBus.DBusMessage");
        object path = New("Avalonia.DBus.DBusObjectPath", AvaloniaAtSpi.RootPath);
        object call = message.GetMethod("CreateMethodCall")!.Invoke(null,
            [FakeWire.Name, path, "org.freedesktop.DBus.Properties", "Get", new object[] { "org.a11y.atspi.Accessible", property }])!;
        message.GetProperty("Serial")!.SetValue(call, ++_calls);
        message.GetProperty("Sender")!.SetValue(call, ":1.1");
        _wire.Receive(call);
        object? reply = null;
        Assert.IsTrue(BoardWindow.WaitFor(
            () => (reply = _wire.Sent().FirstOrDefault(sent => Equals(Get(sent, "ReplySerial"), _calls))) is not null, TimeSpan.FromSeconds(30)), "The application's object answers.");
        object? value = Get(((IEnumerable<object>)Get(reply!, "Body")!).First(), "Value");
        return value is IEnumerable<object> fields ? string.Join(" ", fields) : $"{value}";
    }

    public static void Until(Task work)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => work.IsCompleted, TimeSpan.FromSeconds(30)), "The work ends.");
        work.GetAwaiter().GetResult();
    }

    private static Type Library(string name) => s_library.GetType(name) ?? throw new AssertFailedException($"Avalonia has no {name}.");

    private static object New(string type, params object?[] arguments) =>
        Activator.CreateInstance(Library(type), Any & ~BindingFlags.Static, null, arguments, null)!;

    private static object? Call(object target, string method, params object?[] arguments) =>
        target.GetType().GetMethod(method, Any)!.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);

    private static object? Get(object target, string member) =>
        target.GetType().GetProperty(member, Any) is { } property ? property.GetValue(target) : target.GetType().GetField(member, Any)!.GetValue(target);

    private static void Set(object target, string field, object? value) => target.GetType().GetField(field, Any)!.SetValue(target, value);
}

// The transport under the library's D-Bus connection, made over its internal
// interface at run time.
internal class FakeWire : DispatchProxy
{
    public const string Name = ":1.7";

    private readonly List<object> _sent = [];
    private Type _message = null!;
    private object _incoming = null!;

    public static FakeWire Make(Assembly library)
    {
        var wire = (FakeWire)Create(library.GetType("Avalonia.DBus.IDBusWireConnection")!, typeof(FakeWire));
        wire._message = library.GetType("Avalonia.DBus.DBusMessage")!;
        wire._incoming = typeof(Channel).GetMethod(nameof(Channel.CreateUnbounded), 1, [])!.MakeGenericMethod(wire._message).Invoke(null, null)!;
        return wire;
    }

    public IReadOnlyList<object> Sent()
    {
        lock (_sent)
        {
            return [.. _sent];
        }
    }

    public void Receive(object message)
    {
        object writer = _incoming.GetType().GetProperty("Writer")!.GetValue(_incoming)!;
        writer.GetType().GetMethod("TryWrite")!.Invoke(writer, [message]);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod!.Name)
        {
            case "SendAsync":
                Keep(args![0]!);
                return Task.CompletedTask;
            case "SendWithReplyAsync":
                // The desktop's answer to a new application is an object's
                // name and path, as the call's own argument is.
                Keep(args![0]!);
                object body = ((IEnumerable<object>)_message.GetProperty("Body")!.GetValue(args[0])!).ToArray();
                object reply = _message.GetMethod("CreateReply")!.Invoke(args[0], [body])!;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(_message).Invoke(null, [reply]);
            case "get_ReceivingReader":
                return _incoming.GetType().GetProperty("Reader")!.GetValue(_incoming);
            case "GetUniqueNameAsync":
                return Task.FromResult<string?>(Name);
            case "get_IsPeerToPeer":
                return false;
            default:
                return default(ValueTask);
        }
    }

    private void Keep(object message)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }
    }
}