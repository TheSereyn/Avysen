namespace Avysen.Core.Tests;

public class CoreAssemblyTests
{
    [Test]
    public async Task Core_assembly_loads_with_the_expected_name()
    {
        var assembly = System.Reflection.Assembly.Load("Avysen.Core");

        await Assert.That(assembly.GetName().Name).IsEqualTo("Avysen.Core");
    }
}
