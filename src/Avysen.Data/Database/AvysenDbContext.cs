using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Database;

public sealed class AvysenDbContext(DbContextOptions<AvysenDbContext> options) : DbContext(options)
{
    public DbSet<Core.Settings.Setting> Settings => Set<Core.Settings.Setting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AvysenDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Instants are stored as UTC ticks so SQLite can sort and compare them (decision 0008).
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UtcTicksConverter>();
    }
}
