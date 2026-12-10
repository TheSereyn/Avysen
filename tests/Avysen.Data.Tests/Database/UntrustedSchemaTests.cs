using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Database;

public class UntrustedSchemaTests
{
    [Test]
    public async Task Every_connection_runs_with_the_schema_untrusted()
    {
        using var database = await Backups.BackupStoreTests.MigratedAsync();
        await using var context = database.CreateDbContext();

        var trusted = await context.Database.SqlQueryRaw<long>("SELECT trusted_schema AS Value FROM pragma_trusted_schema").SingleAsync();

        await Assert.That(trusted).IsEqualTo(0);
    }
}
