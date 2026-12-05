using Avysen.Data.Records;
using Avysen.Data.Settings;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Settings;

public class SettingsStoreTests
{
    [Test]
    public async Task A_setting_never_saved_is_not_found()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new SettingsStore(database);

        await Assert.That(await store.FindValueAsync("theme")).IsNull();
    }

    [Test]
    public async Task Saving_adds_a_setting_then_updates_it()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new SettingsStore(database);

        await store.SaveValueAsync("theme", "\"dark\"");
        await store.SaveValueAsync("theme", "\"light\"");

        await Assert.That(await store.FindValueAsync("theme")).IsEqualTo("\"light\"");
        await using var context = database.CreateDbContext();
        var setting = await context.Settings.SingleAsync();
        await Assert.That(setting.Revision).IsEqualTo(2);
    }

    [Test]
    public async Task Saving_a_deleted_setting_brings_it_back()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new SettingsStore(database);
        await store.SaveValueAsync("theme", "\"dark\"");
        await using (var context = database.CreateDbContext())
        {
            var setting = await context.Settings.SingleAsync();
            setting.DeletedAt = database.Time.GetUtcNow();
            await context.SaveChangesAsync();
        }

        await Assert.That(await store.FindValueAsync("theme")).IsNull();
        await store.SaveValueAsync("theme", "\"light\"");

        await Assert.That(await store.FindValueAsync("theme")).IsEqualTo("\"light\"");
        await using var reading = database.CreateDbContext();
        await Assert.That(await reading.Settings.IncludingDeleted().CountAsync()).IsEqualTo(1);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
