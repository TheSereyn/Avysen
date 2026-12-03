using Avysen.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Settings;

public class SettingStorageTests
{
    [Test]
    public async Task Stores_instants_as_utc_ticks_and_reads_them_back_in_utc()
    {
        using var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        var created = new DateTimeOffset(2026, 3, 29, 1, 30, 0, TimeSpan.FromHours(1));
        var id = Guid.CreateVersion7();

        await using (var context = database.CreateDbContext())
        {
            context.Settings.Add(NewSetting(id, "theme", created));
            await context.SaveChangesAsync();
        }

        await using var reading = database.CreateDbContext();
        var stored = await reading.Settings.SingleAsync(setting => setting.Id == id);
        await Assert.That(stored.CreatedAt).IsEqualTo(created);
        await Assert.That(stored.CreatedAt.Offset).IsEqualTo(TimeSpan.Zero);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT CreatedAt FROM Settings").Single())
            .IsEqualTo(created.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task Orders_by_instant_in_the_database()
    {
        using var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        var earlier = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(5));
        var later = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

        await using (var context = database.CreateDbContext())
        {
            context.Settings.AddRange(NewSetting(Guid.CreateVersion7(), "later", later), NewSetting(Guid.CreateVersion7(), "earlier", earlier));
            await context.SaveChangesAsync();
        }

        await using var reading = database.CreateDbContext();
        var keys = await reading.Settings.OrderBy(setting => setting.CreatedAt).Select(setting => setting.Key).ToListAsync();
        await Assert.That(keys).IsEquivalentTo(["earlier", "later"]);
    }

    [Test]
    public async Task Keys_are_unique()
    {
        using var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        await using var context = database.CreateDbContext();
        context.Settings.AddRange(
            NewSetting(Guid.CreateVersion7(), "theme", database.Time.GetUtcNow()),
            NewSetting(Guid.CreateVersion7(), "theme", database.Time.GetUtcNow()));

        await Assert.That(() => context.SaveChangesAsync()).Throws<DbUpdateException>();
    }

    [Test]
    public async Task A_stale_revision_is_a_concurrency_conflict()
    {
        using var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        var id = Guid.CreateVersion7();
        await using (var context = database.CreateDbContext())
        {
            context.Settings.Add(NewSetting(id, "theme", database.Time.GetUtcNow()));
            await context.SaveChangesAsync();
        }

        await using var first = database.CreateDbContext();
        await using var second = database.CreateDbContext();
        var mine = await first.Settings.SingleAsync(setting => setting.Id == id);
        var theirs = await second.Settings.SingleAsync(setting => setting.Id == id);
        theirs.Value = "\"dark\"";
        theirs.Revision++;
        await second.SaveChangesAsync();

        mine.Value = "\"light\"";
        mine.Revision++;

        await Assert.That(() => first.SaveChangesAsync()).Throws<DbUpdateConcurrencyException>();
    }

    private static Setting NewSetting(Guid id, string key, DateTimeOffset at) => new()
    {
        Id = id,
        Key = key,
        Value = "\"system\"",
        CreatedAt = at,
        UpdatedAt = at,
        Revision = 1,
    };
}
