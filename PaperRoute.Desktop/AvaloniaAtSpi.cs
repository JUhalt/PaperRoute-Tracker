using System.Reflection;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop;

// The parts of Avalonia's AT-SPI server (its accessibility on Linux) that
// AtSpiFollower uses. They are internal to Avalonia 12.1.6, so they are found
// by name. Find gives them only if every one is there in the shape it had, and
// otherwise says which are not: AtSpiFollowerTests fails on an update of
// Avalonia that changes one.
public sealed class AvaloniaAtSpi
{
    // The desktop, as every application names its parent (atk-bridge, #22697).
    public const string RegistryName = "org.a11y.atspi.Registry";
    public const string RootPath = "/org/a11y/atspi/accessible/root";

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private const string AtSpi = "Avalonia.FreeDesktop.AtSpi";

    private readonly PropertyInfo _locator, _platformServer;
    private readonly MethodInfo _getService;
    private readonly Type _windowing, _platform, _accessible;
    private readonly PropertyInfo _connection, _context, _hasListeners, _nodeEvents;
    private readonly FieldInfo _root, _rootEvents, _rootRegistration, _isEmbedded, _embedding;
    private readonly MethodInfo _node, _sayActivated, _sayFocused, _registerRoot, _readChildren, _register, _send, _noProperties;
    private readonly ConstructorInfo _rootHandler, _applicationHandler, _reference, _path, _variant;

    private AvaloniaAtSpi(List<string> missing)
    {
        Type locator = Named(typeof(Visual).Assembly, "Avalonia.AvaloniaLocator");
        _windowing = Named(typeof(Control).Assembly, "Avalonia.Platform.IWindowingPlatform");
        _platform = Named(Library("Avalonia.X11"), "Avalonia.X11.AvaloniaX11Platform");
        Assembly library = Library(AtSpi);
        Type server = Named(library, AtSpi + ".AtSpiServer");
        Type node = Named(library, AtSpi + ".AtSpiNode");
        Type windowNode = Named(library, AtSpi + ".RootAtSpiNode");
        Type root = Named(library, AtSpi + ".ApplicationAtSpiNode");
        Type events = Named(library, AtSpi + ".Handlers.AtSpiEventObjectHandler");
        Type reference = Named(library, AtSpi + ".DBusXml.AtSpiObjectReference");
        Type connection = Named(library, "Avalonia.DBus.DBusConnection");
        Type path = Named(library, "Avalonia.DBus.DBusObjectPath");
        Type variant = Named(library, "Avalonia.DBus.DBusVariant");
        _accessible = Named(library, AtSpi + ".DBusXml.IOrgA11yAtspiAccessible");

        _locator = Property(locator, "Current", null);
        _getService = Method(_locator.PropertyType, "GetService", typeof(object), typeof(Type));
        _platformServer = Property(_platform, "AtSpiServer", server);

        _connection = Property(server, "A11yConnection", connection);
        _context = Property(server, "SyncContext", typeof(SynchronizationContext));
        _hasListeners = Property(server, "HasEventListeners", typeof(bool));
        _root = Field(server, "_appRoot", root);
        _rootEvents = Field(server, "_appRootEventHandler", events);
        _rootRegistration = Field(server, "_appRootRegistration", typeof(IDisposable));
        _isEmbedded = Field(server, "_isEmbedded", typeof(bool));
        _embedding = Field(server, "_embedTask", typeof(Task));
        _registerRoot = Method(server, "BuildAndRegisterAppRootAsync", typeof(Task));
        _node = Method(server, "TryGetAttachedNode", node, typeof(AutomationPeer));
        _sayActivated = Method(server, "EmitWindowActivationChange", typeof(void), windowNode, typeof(bool));
        _sayFocused = Method(server, "EmitFocusChange", typeof(void), node);

        _readChildren = Method(node, "EnsureChildren", null);
        _nodeEvents = Property(node, "EventObjectHandler", events);
        _send = Method(events, "EmitSignal", typeof(void), typeof(string), typeof(object[]));
        _noProperties = Method(events, "EmptyProperties", typeof(Dictionary<,>).MakeGenericType(typeof(string), variant));

        _rootHandler = Constructor(Named(library, AtSpi + ".ApplicationAccessibleHandler"), server, root);
        _applicationHandler = Constructor(Named(library, AtSpi + ".ApplicationNodeApplicationHandler"));
        _reference = Constructor(reference, typeof(string), path);
        _path = Constructor(path, typeof(string));
        _variant = Constructor(variant, typeof(object));
        _register = Method(connection, "RegisterObjects", typeof(Task<IDisposable>), path, typeof(IEnumerable<object>), typeof(SynchronizationContext));
        if (Property(_accessible, "Parent", reference) is { CanWrite: true })
        {
            missing.Add("IOrgA11yAtspiAccessible.Parent can be written");
        }

        // What is not there is written down, and something that is stands in
        // for it, so that one look names every part that has gone.
        Assembly Library(string name)
        {
            try
            {
                return Assembly.Load(name);
            }
            catch (IOException)
            {
                missing.Add(name + ".dll");
                return typeof(object).Assembly;
            }
        }

        Type Named(Assembly assembly, string name) =>
            assembly.GetType(name) ?? Without(name, typeof(Nothing));

        PropertyInfo Property(Type owner, string name, Type? type) =>
            owner.GetProperty(name, Any) is { CanRead: true } found && (type is null || found.PropertyType == type)
                ? found : Without($"{owner.Name}.{name}", typeof(string).GetProperty(nameof(string.Length))!);

        FieldInfo Field(Type owner, string name, Type type) =>
            owner.GetField(name, Any) is { } found && found.FieldType == type
                ? found : Without($"{owner.Name}.{name}", typeof(string).GetField(nameof(string.Empty))!);

        MethodInfo Method(Type owner, string name, Type? returns, params Type[] takes) =>
            owner.GetMethod(name, Any, takes) is { } found && (returns is null || found.ReturnType == returns)
                ? found : Without($"{owner.Name}.{name}({string.Join(", ", takes.Select(type => type.Name))})", typeof(object).GetMethod(nameof(ToString))!);

        ConstructorInfo Constructor(Type owner, params Type[] takes) =>
            owner.GetConstructor(Any & ~BindingFlags.Static, takes)
            ?? Without($"new {owner.Name}({string.Join(", ", takes.Select(type => type.Name))})", typeof(object).GetConstructor([])!);

        T Without<T>(string part, T standIn)
        {
            missing.Add(part);
            return standIn;
        }
    }

    // Every part, or null and the names of those that are not there.
    public static AvaloniaAtSpi? Find(out IReadOnlyList<string> missing)
    {
        var names = new List<string>();
        var found = new AvaloniaAtSpi(names);
        missing = names;
        return names.Count == 0 ? found : null;
    }

    // The running server, or null: none on another platform, and none on a
    // Linux desktop without an accessibility bus.
    public object? RunningServer()
    {
        object? platform = Call(_getService, _locator.GetValue(null), _windowing);
        return _platform.IsInstanceOfType(platform) ? _platformServer.GetValue(platform) : null;
    }

    // Whether a screen reader has asked for events, as the server knows it.
    public Func<bool> Listening(object server) => _hasListeners.GetMethod!.CreateDelegate<Func<bool>>(server);

    // The server tells the desktop of the application once, with its first
    // window: the call on its way, or null, and whether it was answered.
    public Task? Embedding(object server) => (Task?)_embedding.GetValue(server);

    public bool IsEmbedded(object server) => (bool)_isEmbedded.GetValue(server)!;

    // The application's own handler with the desktop as its parent.
    public object RootHandler(object server, object root)
    {
        object desktop = _reference.Invoke([RegistryName, _path.Invoke([RootPath])]);
        return ApplicationWithParent.Over(_accessible, _rootHandler.Invoke([server, root]), desktop);
    }

    // Registers the application's object again with that handler in the place
    // of the library's. The connection takes the two steps in this order and
    // before anything asked of it later. If it refuses, the library's own
    // registration is made again.
    public async Task GiveApplicationItsParentAsync(object server)
    {
        object connection = _connection.GetValue(server)!;
        object[] handlers = [RootHandler(server, _root.GetValue(server)!), _applicationHandler.Invoke(null), _rootEvents.GetValue(server)!];
        object path = _path.Invoke([RootPath]);
        ((IDisposable?)_rootRegistration.GetValue(server))?.Dispose();
        try
        {
            _rootRegistration.SetValue(server, await (Task<IDisposable>)Call(_register, connection, path, handlers, _context.GetValue(server))!);
        }
        catch (Exception)
        {
            await (Task)Call(_registerRoot, server)!;
            throw;
        }
    }

    // The element's place on the accessibility bus, or null while it has none.
    public object? NodeOf(object server, AutomationPeer peer) => Call(_node, server, peer);

    // Gives the element's children theirs, as when a screen reader reads them.
    public void ReadChildren(object node) => Call(_readChildren, node);

    public void SayActivated(object server, object windowNode) => Call(_sayActivated, server, windowNode, true);

    public void SayFocused(object server, object node) => Call(_sayFocused, server, node);

    // AT-SPI's Announcement: the text to be spoken, and how soon (1 polite, 2
    // assertive, as Avalonia's live settings are numbered).
    public void Announce(object node, string text, int politeness)
    {
        if (_nodeEvents.GetValue(node) is { } events)
        {
            Call(_send, events, "Announcement", new object[] { string.Empty, politeness, 0, _variant.Invoke([text]), Call(_noProperties, null)! });
        }
    }

    private static object? Call(MethodInfo method, object? target, params object?[] arguments) =>
        method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);

    private static class Nothing;
}

// The library's handler of the application's object in all but its parent. The
// interface is internal to Avalonia, so this is made over it at run time.
public class ApplicationWithParent : DispatchProxy
{
    private object? _library;
    private object? _parent;

    public static object Over(Type accessible, object library, object parent)
    {
        object handler = Create(accessible, typeof(ApplicationWithParent));
        var made = (ApplicationWithParent)handler;
        made._library = library;
        made._parent = parent;
        return handler;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name == "get_Parent" ? _parent : targetMethod?.Invoke(_library, BindingFlags.DoNotWrapExceptions, null, args, null);
}