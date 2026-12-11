using System.Reflection;
using Xunit;

namespace PigeonRacing.UnitTests;

public class ScaffoldTests
{
    [Fact]
    public void CoreAssembly_ReferencesOnlyBaseClassLibrary()
    {
        var core = Assembly.Load("PigeonRacing.Core");

        Assert.All(core.GetReferencedAssemblies(),
            reference => Assert.StartsWith("System.", reference.Name, StringComparison.Ordinal));
    }
}
