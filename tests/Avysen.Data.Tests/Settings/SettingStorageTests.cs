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
        var id = await AddWithCreatedTimeAsync(database, "theme", created);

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

        await AddWithCreatedTimeAsync(database, "later", later);
        await AddWithCreatedTimeAsync(database, "earlier", earlier);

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
        context.Settings.AddRange(NewSetting("theme"), NewSetting("theme"));

        await Assert.That(() => context.SaveChangesAsync()).Throws<DbUpdateException>();
    }

    /// <summary>Adds a setting, then sets its created time, which saving otherwise takes from the clock.</summary>
    private static async Task<Guid> AddWithCreatedTimeAsync(TemporaryDatabase database, string key, DateTimeOffset createdAt)
    {
        await using var context = database.CreateDbContext();
        var setting = NewSetting(key);
        context.Settings.Add(setting);
        await context.SaveChangesAsync();
        setting.CreatedAt = createdAt;
        await context.SaveChangesAsync();
        return setting.Id;
    }

    private static Setting NewSetting(string key) => new() { Key = key, Value = "\"system\"" };
}
