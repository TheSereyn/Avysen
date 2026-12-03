namespace Avysen.Data.Tests;

public class DataAssemblyTests
{
    [Test]
    public async Task Data_assembly_loads_with_the_expected_name()
    {
        var assembly = System.Reflection.Assembly.Load("Avysen.Data");

        await Assert.That(assembly.GetName().Name).IsEqualTo("Avysen.Data");
    }
}
