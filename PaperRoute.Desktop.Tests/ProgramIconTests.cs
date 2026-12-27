using System.Reflection.PortableExecutable;

namespace PaperRoute.Desktop.Tests;

// The program file carries PaperRoute's icon. Without it File Explorer and Task
// Manager showed Windows' plain one. The build puts the icon into the app's
// assembly and copies it from there into the .exe, so the assembly is read here,
// on every system.
[TestClass]
public sealed class ProgramIconTests
{
    private const int IconGroup = 14;

    [TestMethod]
    public void TheProgramFileCarriesAnIcon()
    {
        using FileStream file = File.OpenRead(typeof(App).Assembly.Location);
        Assert.Contains(IconGroup, ResourceKinds(file), "The program has no icon of its own.");
    }

    [TestMethod]
    public void TheExeCarriesAnIcon()
    {
        string program = Path.ChangeExtension(typeof(App).Assembly.Location, ".exe");
        if (!OperatingSystem.IsWindows())
        {
            Assert.IsFalse(File.Exists(program), "Only Windows starts an .exe.");
            return;
        }

        using FileStream file = File.OpenRead(program);
        Assert.Contains(IconGroup, ResourceKinds(file), "The .exe has no icon of its own.");
    }

    // The kinds of resources of a Windows program file: the first level of its
    // resource tree, 16 bytes of header and then 8 for each kind.
    private static List<int> ResourceKinds(Stream file)
    {
        using var program = new PEReader(file);
        DirectoryEntry resources = program.PEHeaders.PEHeader!.ResourceTableDirectory;
        if (resources.Size == 0)
        {
            return [];
        }

        byte[] tree = [.. program.GetSectionData(resources.RelativeVirtualAddress).GetContent()];
        int count = BitConverter.ToUInt16(tree, 12) + BitConverter.ToUInt16(tree, 14);
        return [.. Enumerable.Range(0, count).Select(index => (int)BitConverter.ToUInt32(tree, 16 + (8 * index)))];
    }
}
