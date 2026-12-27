using System.Reflection;
using Avalonia;
using PaperRoute.Desktop.Platform;
using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Tests.Platform;

// The window's X11 class (release design 2.7, build 22 / PK1c): the package
// id inside an AppImage, the StartupWMClass vpk writes into its desktop entry,
// so an installed copy of that entry ties the window to it (GNOME does not read
// the entry inside the AppImage); Avalonia's own class everywhere else.
// The class on a real packed window is read with xprop in the required Linux
// job (build.yml, "Check the packed window's class"); these tests show the
// rule and that Program.Configure hands the class to Avalonia's X11 options.
[TestClass]
public sealed class X11WindowClassTests
{
    private const string AppImage = "/home/person/Applications/JUhalt.PaperRouteTracker.Rehearsal-linux-x64-preview.AppImage";
    private const string Mount = "/tmp/.mount_JUhaltAbC123";
    private const string MountedProgram = Mount + "/usr/bin/PaperRouteTracker";
    private const string RehearsalId = "JUhalt.PaperRouteTracker.Rehearsal";

    [TestMethod]
    [DataRow(AppImage, Mount, MountedProgram, false, RehearsalId, RehearsalId,
        DisplayName = "inside an AppImage: the rehearsal id")]
    [DataRow(AppImage, Mount, MountedProgram, false, "JUhalt.PaperRouteTracker", "JUhalt.PaperRouteTracker",
        DisplayName = "inside an AppImage: the release id")]
    [DataRow(AppImage, Mount, MountedProgram, false, null, null,
        DisplayName = "inside an AppImage, but Velopack read no id: Avalonia's class")]
    [DataRow(AppImage, Mount, MountedProgram, false, "", null,
        DisplayName = "inside an AppImage, an empty id: Avalonia's class")]
    [DataRow(AppImage, Mount, MountedProgram, false, "JUhalt.PaperRoute Tracker", null,
        DisplayName = "an id with a space: Avalonia's class")]
    [DataRow(AppImage, Mount, MountedProgram, false, "JUhalt.PaperRouteTracker\u00E9", null,
        DisplayName = "an id beyond ASCII, which Avalonia would mangle: Avalonia's class")]
    [DataRow(null, null, "/home/person/trial/PaperRoute.Desktop", false, RehearsalId, null,
        DisplayName = "Linux outside an AppImage, even with an id: Avalonia's class")]
    [DataRow("/home/person/Applications/Editor-x86_64.AppImage", "/tmp/.mount_EditorXyZ", "/opt/paperroute/PaperRouteTracker", false, RehearsalId, null,
        DisplayName = "an APPIMAGE a child inherited, outside its APPDIR: Avalonia's class")]
    [DataRow(null, null, "/Applications/PaperRoute Tracker Rehearsal.app/Contents/MacOS/PaperRouteTracker", true, RehearsalId, null,
        DisplayName = "a Mac bundle with an id: not touched")]
    [DataRow(null, null, @"C:\Users\person\AppData\Local\JUhalt.PaperRouteTracker\current\PaperRouteTracker.exe", false, "JUhalt.PaperRouteTracker", null,
        DisplayName = "a Windows install with an id: not touched")]
    public void TheClassIsThePackageIdOnlyInsideAnAppImage(string? appImage, string? appDir, string processPath, bool isMacOS,
        string? packageId, string? expected)
    {
        RelaunchTarget target = RelaunchTarget.For(appImage, appDir, processPath, path => path == appImage, isMacOS);

        Assert.AreEqual(expected, X11WindowClass.For(target, packageId),
            $"The class for {target.Source} with the package id '{packageId}'.");
    }

    // Fails when Configure drops the class it is given, or passes X11 options
    // when it is given none (outside a package the builder stays as today).
    [TestMethod]
    public void ConfigurePassesTheClassOn()
    {
        AppBuilder withClass = Configure(AppBuilder.Configure<App>(), RehearsalId);
        AppBuilder withoutClass = Configure(AppBuilder.Configure<App>(), null);

        X11PlatformOptions[] given = X11OptionsOf(withClass);
        Assert.HasCount(1, given, "Configure with a class must pass exactly one X11PlatformOptions to the builder.");
        Assert.AreEqual(RehearsalId, given[0].WmClass, "The X11 options Configure passes carry another class.");
        Assert.IsEmpty(X11OptionsOf(withoutClass), "Configure without a class passed X11 options; the window must keep Avalonia's own class.");
    }

    // A test process runs from no AppImage and never runs Velopack, so the
    // builder every start uses passes no class: an unpacked build keeps
    // "PaperRoute.Desktop", as today.
    [TestMethod]
    public void OutsideAPackageTheWindowKeepsAvaloniasClass()
    {
        Assert.IsNull(X11WindowClass.ForThisProcess(), "A process outside a package was given a class.");
        Assert.IsEmpty(X11OptionsOf(Configure(AppBuilder.Configure<App>())), "The builder of a process outside a package passed X11 options.");
        Assert.AreEqual("PaperRoute.Desktop", typeof(App).Assembly.GetName().Name,
            "The development build's assembly, and so Avalonia's default class, is not PaperRoute.Desktop.");
    }

    // Program.Configure, which is internal to the app, called through
    // reflection as ProgramSourceTests reads Main: with a class, and as every
    // start calls it, with none given.
    private static AppBuilder Configure(AppBuilder builder, string? windowClass) =>
        CallConfigure([typeof(AppBuilder), typeof(string)], [builder, windowClass]);

    private static AppBuilder Configure(AppBuilder builder) => CallConfigure([typeof(AppBuilder)], [builder]);

    private static AppBuilder CallConfigure(Type[] parameters, object?[] arguments)
    {
        Type? program = typeof(App).Assembly.GetType("PaperRoute.Desktop.Program");
        Assert.IsNotNull(program, "PaperRoute.Desktop has no Program class.");
        MethodInfo? configure = program.GetMethod("Configure", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, parameters);
        Assert.IsNotNull(configure, $"Program has no static Configure({string.Join(", ", parameters.Select(p => p.Name))}).");
        return (AppBuilder)configure.Invoke(null, arguments)!;
    }

    // The X11PlatformOptions a builder will bind when it is set up: AppBuilder
    // keeps each With<T>(T) as a closure over the options in its private
    // _optionsInitializers (Avalonia 12.1.6 and 12.2.1, src/Avalonia.Controls/
    // AppBuilder.cs). Read, never invoked, so nothing is bound in this process.
    private static X11PlatformOptions[] X11OptionsOf(AppBuilder builder)
    {
        FieldInfo? field = typeof(AppBuilder).GetField("_optionsInitializers", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "AppBuilder has no _optionsInitializers field in this Avalonia: read how With<T>(T) keeps its options and change this reader.");
        if (field.GetValue(builder) is not Delegate initializers)
        {
            return [];
        }

        return [.. initializers.GetInvocationList()
            .Select(each => each.Target)
            .Where(target => target is not null)
            .SelectMany(target => target!.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(X11PlatformOptions))
                .Select(f => (X11PlatformOptions)f.GetValue(target)!))];
    }
}
