using Avysen.Core.Records;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Database;

/// <summary>
/// The database. Create one per operation through <see cref="IDbContextFactory{TContext}"/>. Saving
/// stamps every record's common fields and turns a stale revision into a <see cref="RecordConflictException"/>.
/// </summary>
public sealed class AvysenDbContext(DbContextOptions<AvysenDbContext> options, TimeProvider timeProvider) : DbContext(options)
{
    internal TimeProvider TimeProvider => timeProvider;

    public DbSet<Core.Settings.Setting> Settings => Set<Core.Settings.Setting>();

    public DbSet<Core.Areas.Area> Areas => Set<Core.Areas.Area>();

    public DbSet<Core.Tasks.WorkTask> Tasks => Set<Core.Tasks.WorkTask>();

    public DbSet<Core.Tasks.TaskActivity> TaskActivity => Set<Core.Tasks.TaskActivity>();

    public DbSet<Core.Captures.Capture> Captures => Set<Core.Captures.Capture>();

    public DbSet<Core.Captures.CaptureOutput> CaptureOutputs => Set<Core.Captures.CaptureOutput>();

    public DbSet<Core.Pages.LibraryPage> Pages => Set<Core.Pages.LibraryPage>();

    public DbSet<Core.Pages.PageContent> PageContents => Set<Core.Pages.PageContent>();

    public DbSet<Core.Pages.RecordLink> Links => Set<Core.Pages.RecordLink>();

    public DbSet<Core.Pages.AreaPageEntry> AreaPages => Set<Core.Pages.AreaPageEntry>();

    public DbSet<Core.Attachments.Attachment> Attachments => Set<Core.Attachments.Attachment>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var stamps = RecordStamps.Apply(ChangeTracker, timeProvider.GetUtcNow());
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            stamps.Undo();
            throw RecordStamps.Conflict(exception);
        }
        catch
        {
            stamps.Undo();
            throw;
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var stamps = RecordStamps.Apply(ChangeTracker, timeProvider.GetUtcNow());
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            stamps.Undo();
            throw RecordStamps.Conflict(exception);
        }
        catch
        {
            stamps.Undo();
            throw;
        }
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(UntrustedSchema.Instance);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AvysenDbContext).Assembly);
        RecordFilters.Apply(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Instants are stored as UTC ticks so SQLite can sort and compare them (decision 0008).
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UtcTicksConverter>();
    }
}
