using System.Reflection;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.CoreSurface;

// The Friend scan (build 5, #420; plan section 2, point 5). The interface does
// not depend on a friend grant: every item of the core that it uses is Public.
// Until 1.1 the core granted its internals to PaperRoute.ViewModels, and a list
// here named each Friend item it used, with its fate; the list is empty now and
// gone, and so are the grants (CoreGrantTests), so the compiler refuses a new
// use, a Friend constant's too. This reads what the compiled assemblies
// reference and stays as the second lock, because the core still grants its
// internals to test projects, and an assembly that takes one of their names
// would pass the compiler.
[TestClass]
public sealed class FriendUseTests
{
    [TestMethod]
    public void NoFriendUseIsLeftForRelease()
    {
        FriendUses found = FriendUseReader.Read(
        [
            typeof(ILibrarySession).Assembly.Location,
            typeof(App).Assembly.Location,
        ]);

        Assert.IsEmpty(found.Unresolved,
            "References into the core that the loaded core does not have (is the build stale?):" +
            Environment.NewLine + string.Join(Environment.NewLine, found.Unresolved));
        Assert.IsEmpty(found.Uses,
            "The interface uses Friend items of the core. Make what it needs Public in the core, with a short comment, and " +
            "no more than it needs:" + Environment.NewLine +
            string.Join(Environment.NewLine, found.Uses.Select(use => $"{use.Key} (referenced by {string.Join(", ", use.Value)})")));
    }

    // Teeth: the reader sees the Friend uses of this test project, which holds
    // a grant: a field, a method, and a constructor beside a Public overload.
    [TestMethod]
    [DataRow("F:ManuscriptPipeline.Services.StorageEnvironment.RootOverride")]
    [DataRow("M:ManuscriptPipeline.Services.OnlineAccess.ResetForTests")]
    [DataRow("M:ManuscriptPipeline.Services.ProtectedKeyStore.#ctor(System.String,ManuscriptPipeline.ISecretProtector)")]
    public void TheFriendReaderSeesTheTestsOwnUses(string id)
    {
        FriendUses found = FriendUseReader.Read([typeof(FriendUseTests).Assembly.Location]);

        Assert.IsTrue(found.Uses.ContainsKey(id),
            $"The reader does not report {id}, which this test project references; it reported {found.Uses.Count}: " +
            string.Join(", ", found.Uses.Keys));
        Assert.AreEqual(FriendKind.Declared, FriendUseReader.Classify(id));
    }

    // A member that is Friend only because its type is, whose own declaration
    // says nothing of it, and an ID the core does not have.
    [TestMethod]
    public void TheFriendReaderKnowsAMemberOfAFriendType()
    {
        const string type = "ManuscriptPipeline.UnavailableLauncher";
        Assert.AreEqual(FriendKind.Declared, FriendUseReader.Classify("T:" + type));
        Assert.AreEqual(FriendKind.ThroughItsType, FriendUseReader.Classify("M:" + type + ".#ctor"));
        Assert.IsNull(FriendUseReader.Classify("M:" + type + ".NoSuchMember"));
    }

    // And a Public item is not a Friend use, though the tests use it too.
    [TestMethod]
    public void TheFriendReaderPassesAPublicItem()
    {
        const string constructor = "M:ManuscriptPipeline.Services.ManuscriptRepository.#ctor(System.String,System.String)";
        FriendUses found = FriendUseReader.Read([typeof(FriendUseTests).Assembly.Location]);

        Assert.AreEqual(FriendKind.Public, FriendUseReader.Classify(constructor));
        Assert.IsFalse(found.Uses.ContainsKey(constructor), "A Public constructor was read as a Friend use.");
    }
}
// What FriendUseReader found: each Friend use with the assemblies that make
// it, and the references the loaded core could not resolve.
internal sealed record FriendUses(SortedDictionary<string, SortedSet<string>> Uses, IReadOnlyList<string> Unresolved);

// Public: needs no grant. Declared: the item's own access is Friend,
// Protected Friend or Private Protected. ThroughItsType: the item is itself
// Public (or Protected) but sits in a type that is not public, so its
// declaration holds no such word.
internal enum FriendKind
{
    Public,
    Declared,
    ThroughItsType,
}

// Reads assemblies' references into the core with CoreReferenceReader (from
// metadata, as compiled), resolves each in the loaded core by reflection and
// keeps the Friend ones: a type that is not public (or sits inside one that
// is not), and a member of such a type or with Friend, Protected Friend or
// Private Protected access, each of which needs the core's friend grant.
internal static class FriendUseReader
{
    private const BindingFlags Every =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static Assembly Core => typeof(Manuscript).Assembly;

    public static FriendUses Read(IEnumerable<string> assemblyPaths)
    {
        string coreName = Core.GetName().Name
            ?? throw new InvalidOperationException("The core assembly has no name.");

        var uses = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var unresolved = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string path in assemblyPaths)
        {
            Assert.IsTrue(File.Exists(path), $"The built assembly {path} was not found.");
            string assembly = Path.GetFileNameWithoutExtension(path);
            foreach (CoreReference reference in CoreReferenceReader.Read(path, coreName))
            {
                FriendKind? kind = Classify(reference.Id);
                if (kind is null)
                {
                    unresolved.Add(reference.Id);
                }
                else if (kind != FriendKind.Public)
                {
                    if (!uses.TryGetValue(reference.Id, out SortedSet<string>? users))
                    {
                        users = new SortedSet<string>(StringComparer.Ordinal);
                        uses.Add(reference.Id, users);
                    }

                    users.Add(assembly);
                }
            }
        }

        return new FriendUses(uses, [.. unresolved]);
    }

    // Which kind of item the ID names in the loaded core, or null when the
    // core has no such type or member.
    public static FriendKind? Classify(string id)
    {
        if (id.StartsWith("T:", StringComparison.Ordinal))
        {
            Type? type = ResolveType(id[2..]);
            if (type is null)
            {
                return null;
            }

            if (type.IsVisible)
            {
                return FriendKind.Public;
            }

            return type.IsNotPublic || type.IsNestedAssembly || type.IsNestedFamORAssem || type.IsNestedFamANDAssem
                ? FriendKind.Declared
                : FriendKind.ThroughItsType;
        }

        int open = id.IndexOf('(', StringComparison.Ordinal);
        string head = open < 0 ? id : id[..open];
        int tilde = head.IndexOf('~', StringComparison.Ordinal);
        head = tilde < 0 ? head : head[..tilde];
        int tick = head.IndexOf("``", StringComparison.Ordinal);
        head = tick < 0 ? head : head[..tick];
        int dot = head.LastIndexOf('.');
        Type? parent = ResolveType(head[2..dot]);
        if (parent is null)
        {
            return null;
        }

        string name = head[(dot + 1)..].Replace('#', '.');
        string tail = id[(dot + 1)..];
        MemberInfo? member = id[0] == 'F'
            ? Fields(parent).FirstOrDefault(field => field.Name == name)
            : Methods(parent, name).FirstOrDefault(method => Tail(method) == tail);
        if (member is null)
        {
            return null;
        }

        bool declared = member switch
        {
            FieldInfo field => field.IsAssembly || field.IsFamilyOrAssembly || field.IsFamilyAndAssembly,
            MethodBase method => method.IsAssembly || method.IsFamilyOrAssembly || method.IsFamilyAndAssembly,
            _ => false,
        };
        if (declared)
        {
            return FriendKind.Declared;
        }

        return !parent.IsVisible || !member.DeclaringType!.IsVisible ? FriendKind.ThroughItsType : FriendKind.Public;
    }

    // A documentation name ("Ns.Outer.Inner", generic arity included) to the
    // core's type: each dot from the right may stand for a nesting.
    private static Type? ResolveType(string name)
    {
        Type? type = Core.GetType(name);
        char[] chars = name.ToCharArray();
        for (int i = chars.Length - 1; type is null && i >= 0; i--)
        {
            if (chars[i] == '.')
            {
                chars[i] = '+';
                type = Core.GetType(new string(chars));
            }
        }

        return type;
    }

    private static IEnumerable<FieldInfo> Fields(Type type)
    {
        for (Type? current = type; current is not null; current = current.BaseType)
        {
            foreach (FieldInfo field in current.GetFields(Every | BindingFlags.DeclaredOnly))
            {
                yield return field;
            }
        }
    }

    private static IEnumerable<MethodBase> Methods(Type type, string name)
    {
        if (name == ".ctor")
        {
            return type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }

        if (name == ".cctor")
        {
            return type.TypeInitializer is { } initializer ? [initializer] : [];
        }

        var methods = new List<MethodBase>();
        for (Type? current = type; current is not null; current = current.BaseType)
        {
            methods.AddRange(current.GetMethods(Every | BindingFlags.DeclaredOnly).Where(method => method.Name == name));
        }

        return methods;
    }

    // A method's documentation ID after its type, written as CoreReferenceReader
    // writes a reference's: name, generic arity, parameters, conversion type.
    private static string Tail(MethodBase method)
    {
        string name = method.Name.Replace('.', '#');
        string arity = method.IsGenericMethodDefinition ? "``" + method.GetGenericArguments().Length : string.Empty;
        ParameterInfo[] parameters = method.GetParameters();
        string list = parameters.Length > 0
            ? "(" + string.Join(",", parameters.Select(parameter => TypeName(parameter.ParameterType))) + ")"
            : string.Empty;
        string conversion = method is MethodInfo info && name is "op_Implicit" or "op_Explicit"
            ? "~" + TypeName(info.ReturnType)
            : string.Empty;
        return name + arity + list + conversion;
    }

    // A type as DocIdTypeProvider writes it in a signature.
    private static string TypeName(Type type)
    {
        if (type.IsByRef)
        {
            return TypeName(type.GetElementType()!) + "@";
        }

        if (type.IsPointer)
        {
            return TypeName(type.GetElementType()!) + "*";
        }

        if (type.IsArray)
        {
            string element = TypeName(type.GetElementType()!);
            return type.IsSZArray
                ? element + "[]"
                : element + "[" + string.Join(",", Enumerable.Repeat("0:", type.GetArrayRank())) + "]";
        }

        if (type.IsGenericParameter)
        {
            return (type.IsGenericMethodParameter ? "``" : "`") +
                type.GenericParameterPosition.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (type.IsConstructedGenericType)
        {
            string open = PlainName(type.GetGenericTypeDefinition());
            int tick = open.LastIndexOf('`');
            open = tick < 0 ? open : open[..tick];
            return open + "{" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + "}";
        }

        return PlainName(type);
    }

    // "Ns.Outer.Inner", nesting written with dots.
    private static string PlainName(Type type) =>
        type.DeclaringType is { } outer && !type.IsGenericParameter
            ? PlainName(outer) + "." + type.Name
            : (string.IsNullOrEmpty(type.Namespace) ? type.Name : type.Namespace + "." + type.Name);
}
