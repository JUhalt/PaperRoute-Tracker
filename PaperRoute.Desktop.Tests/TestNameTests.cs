using System.Reflection;

namespace PaperRoute.Desktop.Tests;

// Every result of a test class has a name of its own. A data row's display
// name stands in for its method's name in the results, so two rows, or a row
// and a method, with one name in the same class hide each other from a
// comparison of test names and make a filter by name ambiguous.
[TestClass]
public sealed class TestNameTests
{
    [TestMethod]
    public void EveryTestResultOfAClassHasANameOfItsOwn()
    {
        var clashes = new List<string>();
        foreach (Type type in typeof(TestNameTests).Assembly.GetTypes().Where(type => type.GetCustomAttribute<TestClassAttribute>() is not null))
        {
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
                .Where(method => method.GetCustomAttribute<TestMethodAttribute>() is not null))
            {
                DataRowAttribute[] rows = [.. method.GetCustomAttributes<DataRowAttribute>()];
                IEnumerable<string> names = rows.Length == 0
                    ? [method.Name]
                    : rows.Select(row => row.DisplayName).OfType<string>();
                foreach (string name in names)
                {
                    if (!owners.TryAdd(name, method.Name))
                    {
                        clashes.Add($"{type.Name}: \"{name}\" names a result of {owners[name]} and of {method.Name}");
                    }
                }
            }
        }

        Assert.IsEmpty(clashes, "Results with the same name in one class:\n" + string.Join("\n", clashes));
    }
}
