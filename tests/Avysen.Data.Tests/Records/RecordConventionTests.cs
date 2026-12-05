using Avysen.Core.Records;
using Avysen.Core.Settings;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Records;

// Settings are the only record type so far; the conventions apply to every record type the same way.
public class RecordConventionTests
{
    [Test]
    public async Task Adding_a_record_gives_it_a_uuid_v7_id_times_and_the_first_revision()
    {
        using var database = await MigratedDatabaseAsync();
        var now = database.Time.GetUtcNow();
        var setting = NewSetting("theme");

        await using (var context = database.CreateDbContext())
        {
            context.Settings.Add(setting);
            await context.SaveChangesAsync();
        }

        await Assert.That(setting.Id.Version).IsEqualTo(7);
        await Assert.That(setting.CreatedAt).IsEqualTo(now);
        await Assert.That(setting.UpdatedAt).IsEqualTo(now);
        await Assert.That(setting.Revision).IsEqualTo(1);
        await Assert.That(setting.IsArchived).IsFalse();
        await Assert.That(setting.DeletedAt).IsNull();
    }

    [Test]
    public async Task Ids_sort_in_the_order_records_were_added()
    {
        using var database = await MigratedDatabaseAsync();
        var first = NewSetting("first");
        var second = NewSetting("second");

        await using var context = database.CreateDbContext();
        context.Settings.Add(first);
        await context.SaveChangesAsync();
        database.Time.Advance(TimeSpan.FromMilliseconds(1));
        context.Settings.Add(second);
        await context.SaveChangesAsync();

        await Assert.That(first.Id.CompareTo(second.Id)).IsLessThan(0);
    }

    [Test]
    public async Task Saving_a_change_moves_the_updated_time_and_revision_but_not_the_created_time()
    {
        using var database = await MigratedDatabaseAsync();
        var id = await AddAsync(database, NewSetting("theme"));
        var created = database.Time.GetUtcNow();
        database.Time.Advance(TimeSpan.FromMinutes(5));

        await using (var context = database.CreateDbContext())
        {
            var setting = await context.Settings.SingleAsync(s => s.Id == id);
            setting.Value = "\"dark\"";
            await context.SaveChangesAsync();
        }

        await using var reading = database.CreateDbContext();
        var stored = await reading.Settings.SingleAsync(s => s.Id == id);
        await Assert.That(stored.CreatedAt).IsEqualTo(created);
        await Assert.That(stored.UpdatedAt).IsEqualTo(created.AddMinutes(5));
        await Assert.That(stored.Revision).IsEqualTo(2);
    }

    [Test]
    public async Task Saving_a_stale_revision_raises_a_conflict_and_keeps_the_other_save()
    {
        using var database = await MigratedDatabaseAsync();
        var id = await AddAsync(database, NewSetting("theme"));

        await using var mine = database.CreateDbContext();
        await using var theirs = database.CreateDbContext();
        var myCopy = await mine.Settings.SingleAsync(s => s.Id == id);
        var theirCopy = await theirs.Settings.SingleAsync(s => s.Id == id);
        theirCopy.Value = "\"dark\"";
        await theirs.SaveChangesAsync();

        myCopy.Value = "\"light\"";
        var conflict = await Assert.That(() => mine.SaveChangesAsync()).Throws<RecordConflictException>();

        await Assert.That(conflict!.RecordType).IsEqualTo(nameof(Setting));
        await Assert.That(conflict.RecordId).IsEqualTo(id);
        await Assert.That(myCopy.Revision).IsEqualTo(1);
        await using var reading = database.CreateDbContext();
        var stored = await reading.Settings.SingleAsync(s => s.Id == id);
        await Assert.That(stored.Value).IsEqualTo("\"dark\"");
        await Assert.That(stored.Revision).IsEqualTo(2);
    }

    [Test]
    public async Task A_record_read_in_one_operation_conflicts_when_saved_in_another_after_a_change()
    {
        // The usual flow: a component holds a record read earlier and a later operation saves it.
        using var database = await MigratedDatabaseAsync();
        var id = await AddAsync(database, NewSetting("theme"));
        Setting held;
        await using (var context = database.CreateDbContext())
        {
            held = await context.Settings.AsNoTracking().SingleAsync(s => s.Id == id);
        }

        await using (var context = database.CreateDbContext())
        {
            var other = await context.Settings.SingleAsync(s => s.Id == id);
            other.Value = "\"dark\"";
            await context.SaveChangesAsync();
        }

        held.Value = "\"light\"";
        await using var saving = database.CreateDbContext();
        saving.Settings.Update(held);

        await Assert.That(() => saving.SaveChangesAsync()).Throws<RecordConflictException>();
    }

    [Test]
    public async Task A_record_saved_with_its_current_revision_saves_without_conflict()
    {
        using var database = await MigratedDatabaseAsync();
        var id = await AddAsync(database, NewSetting("theme"));
        Setting held;
        await using (var context = database.CreateDbContext())
        {
            held = await context.Settings.AsNoTracking().SingleAsync(s => s.Id == id);
        }

        held.Value = "\"light\"";
        await using (var saving = database.CreateDbContext())
        {
            saving.Settings.Update(held);
            await saving.SaveChangesAsync();
        }

        await Assert.That(held.Revision).IsEqualTo(2);
    }

    [Test]
    public async Task Deleted_and_archived_records_are_hidden_by_default()
    {
        using var database = await MigratedDatabaseAsync();
        await SeedFilterCasesAsync(database);

        await using var context = database.CreateDbContext();
        var keys = await context.Settings.Select(s => s.Key).ToListAsync();

        await Assert.That(keys).IsEquivalentTo(["live"]);
    }

    [Test]
    public async Task Switching_off_the_deleted_filter_shows_deleted_records_but_not_archived_ones()
    {
        using var database = await MigratedDatabaseAsync();
        await SeedFilterCasesAsync(database);

        await using var context = database.CreateDbContext();
        var keys = await context.Settings.IncludingDeleted().Select(s => s.Key).ToListAsync();

        await Assert.That(keys).IsEquivalentTo(["live", "deleted"]);
    }

    [Test]
    public async Task Switching_off_the_archived_filter_shows_archived_records_but_not_deleted_ones()
    {
        using var database = await MigratedDatabaseAsync();
        await SeedFilterCasesAsync(database);

        await using var context = database.CreateDbContext();
        var keys = await context.Settings.IncludingArchived().Select(s => s.Key).ToListAsync();

        await Assert.That(keys).IsEquivalentTo(["live", "archived"]);
    }

    [Test]
    public async Task Switching_off_both_filters_shows_every_record()
    {
        using var database = await MigratedDatabaseAsync();
        await SeedFilterCasesAsync(database);

        await using var context = database.CreateDbContext();
        var keys = await context.Settings.IncludingDeleted().IncludingArchived().Select(s => s.Key).ToListAsync();

        await Assert.That(keys).IsEquivalentTo(["live", "deleted", "archived", "archived and deleted"]);
    }

    private static async Task SeedFilterCasesAsync(TemporaryDatabase database)
    {
        await using var context = database.CreateDbContext();
        var now = database.Time.GetUtcNow();
        context.Settings.AddRange(
            NewSetting("live"),
            NewSetting("deleted", deletedAt: now),
            NewSetting("archived", archived: true),
            NewSetting("archived and deleted", archived: true, deletedAt: now));
        await context.SaveChangesAsync();
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }

    private static async Task<Guid> AddAsync(TemporaryDatabase database, Setting setting)
    {
        await using var context = database.CreateDbContext();
        context.Settings.Add(setting);
        await context.SaveChangesAsync();
        return setting.Id;
    }

    private static Setting NewSetting(string key, bool archived = false, DateTimeOffset? deletedAt = null) =>
        new() { Key = key, Value = "\"system\"", IsArchived = archived, DeletedAt = deletedAt };
}
