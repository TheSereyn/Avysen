using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Avysen.Data.Database;

/// <summary>Lets <c>dotnet ef</c> build the model without starting the host.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AvysenDbContext>
{
    public AvysenDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AvysenDbContext>()
            .UseSqlite(DatabaseLocation.InDirectory(Path.GetTempPath()).ConnectionString)
            .Options,
            TimeProvider.System);
}
