using System.Globalization;
using Avysen.Core.Pages;
using Avysen.Data.Pages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TUnit.Assertions.Enums;

namespace Avysen.Data.Tests.Database;

/// <summary>Moving each page's single Area into Areas that hold pages (decision 0026), from a database as 0.3.0 left it.</summary>
public class AreaPagesMigrationTests
{
    // The areas and pages of a 0.3.0 database: Garden is inside Home, Old club is archived and Removed area deleted.
    private static readonly (string Id, string Name, string? Parent, bool Archived, bool Deleted)[] _areas =
    [
        (Id(1), "Home", null, false, false),
        (Id(2), "Garden", Id(1), false, false),
        (Id(3), "Old club", null, true, false),
        (Id(4), "Removed area", null, false, true),
    ];

    private static readonly (string Id, string Title, string? Parent, string? Area, bool Archived, bool Deleted)[] _pages =
    [
        (Id(11), "House", null, Id(1), false, false),
        (Id(12), "Boiler", Id(11), Id(1), false, false),
        (Id(13), "Manual", Id(12), Id(1), false, false),
        (Id(14), "Shed", Id(11), Id(2), false, false),
        (Id(15), "Tools", Id(14), Id(2), false, false),
        (Id(16), "Loose notes", Id(11), null, false, false),
        (Id(17), "Minutes", null, Id(3), false, false),
        (Id(18), "Old journal", null, Id(1), true, false),
        (Id(19), "Removed page", Id(18), Id(1), false, true),
        (Id(20), "Lost", Id(12), Id(4), false, true),
        (Id(21), "Archived inside", Id(13), Id(1), true, false),
        (Id(22), "No area", null, null, false, false),
    ];

    [Test]
    public async Task Each_page_with_an_area_is_added_to_it_unless_its_parent_brings_it_in()
    {
        using var database = await ReleasedDatabaseAsync();

        var backup = await database.CreateMigrator().MigrateAsync();

        // Pages with no parent in the same Area are added; those whose parent shares it come through it.
        var rows = TemporaryDatabase.Query(database.Location.DatabasePath, """
            SELECT "Area"."Name" || ' > ' || "Page"."Title" || ' (' || "AreaPages"."Kind" || ')'
            FROM "AreaPages" JOIN "Areas" AS "Area" ON "Area"."Id" = "AreaPages"."AreaId" JOIN "Pages" AS "Page" ON "Page"."Id" = "AreaPages"."PageId"
            """);
        await Assert.That(rows).IsEquivalentTo(
            ["Home > House (0)", "Garden > Shed (0)", "Old club > Minutes (0)", "Home > Old journal (0)", "Removed area > Lost (0)"],
            CollectionOrdering.Any);
        await Assert.That(backup).IsNotNull().Because("a backup is taken before migrating");
        await Assert.That(File.Exists(backup!)).IsTrue();
    }

    [Test]
    public async Task Every_page_stays_in_the_area_it_had_whatever_the_state_of_either()
    {
        using var database = await ReleasedDatabaseAsync();

        await database.CreateMigrator().MigrateAsync();

        var store = new PageStore(database);
        var pages = await store.ListAllAsync();
        var entries = await store.ListAreaEntriesForPagesAsync(pages.Select(page => page.Id).ToList());
        await Assert.That(pages.Count).IsEqualTo(_pages.Length);
        foreach (var (id, title, _, area, archived, deleted) in _pages)
        {
            var page = pages.Single(candidate => candidate.Id == Guid.Parse(id));
            await Assert.That((page.Title, page.IsArchived, page.DeletedAt is not null)).IsEqualTo((title, archived, deleted));
            var areas = AreaMembership.AreasOf(page.Id, pages, entries);
            if (area is not null)
            {
                await Assert.That(areas.Keys).Contains(Guid.Parse(area)).Because($"{title} must still be in its Area");
            }
        }

        // A page inside another is now in that page's Areas too, as the model has it: Shed is in Home through House.
        var shed = pages.Single(page => page.Title == "Shed");
        await Assert.That(AreaMembership.AreasOf(shed.Id, pages, entries).Keys).IsEquivalentTo([Guid.Parse(Id(1)), Guid.Parse(Id(2))], CollectionOrdering.Any);
        var loose = pages.Single(page => page.Title == "Loose notes");
        await Assert.That(AreaMembership.AreasOf(loose.Id, pages, entries).Keys).IsEquivalentTo([Guid.Parse(Id(1))]);
        var none = pages.Single(page => page.Title == "No area");
        await Assert.That(AreaMembership.AreasOf(none.Id, pages, entries)).IsEmpty();
    }

    [Test]
    public async Task The_entries_are_records_with_uuid_v7_ids_and_the_time_of_migrating()
    {
        using var database = await ReleasedDatabaseAsync();
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        await database.CreateMigrator().MigrateAsync();

        var after = DateTimeOffset.UtcNow.AddSeconds(1);
        await using var context = database.CreateDbContext();
        var entries = await context.AreaPages.IgnoreQueryFilters().ToListAsync();
        await Assert.That(entries.Count).IsEqualTo(5);
        await Assert.That(entries.Select(entry => entry.Id).Distinct().Count()).IsEqualTo(entries.Count);
        foreach (var entry in entries)
        {
            await Assert.That(entry.Id.Version).IsEqualTo(7);
            await Assert.That(entry.Id.Variant & 0b1100).IsEqualTo(0b1000).Because("the variant field starts 10, as RFC 9562 sets for UUID v7");
            await Assert.That(entry.CreatedAt).IsBetween(before, after);
            await Assert.That(entry.UpdatedAt).IsEqualTo(entry.CreatedAt);
            await Assert.That((entry.Revision, entry.IsArchived, entry.DeletedAt, entry.Kind)).IsEqualTo((1L, false, (DateTimeOffset?)null, AreaPageKind.Added));
            // The ID's time is the migration's, to the millisecond.
            var milliseconds = long.Parse(entry.Id.ToString("N")[..12], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            await Assert.That(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)).IsEqualTo(entry.CreatedAt);
        }

        // Stored as EF Core stores every ID, so they match the IDs it looks up.
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages WHERE Id <> upper(Id) OR length(Id) <> 36"))
            .IsEquivalentTo(["0"]);
    }

    [Test]
    public async Task The_pages_lose_their_area_column_and_keep_everything_else()
    {
        using var database = await ReleasedDatabaseAsync();

        await database.CreateMigrator().MigrateAsync();

        var columns = TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT name FROM pragma_table_info('Pages')");
        await Assert.That(columns).IsEquivalentTo(
            ["Id", "Title", "ParentId", "DocumentType", "Width", "CreatedAt", "UpdatedAt", "Revision", "IsArchived", "DeletedAt"], CollectionOrdering.Any);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "PRAGMA foreign_key_check")).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Title || ',' || ifnull(ParentId, '') FROM Pages ORDER BY Id"))
            .IsEquivalentTo(_pages.OrderBy(page => page.Id, StringComparer.Ordinal).Select(page => $"{page.Title},{page.Parent}"), CollectionOrdering.Matching);
    }

    /// <summary>A database migrated as far as 0.3.0 went, holding the areas and pages above.</summary>
    private static async Task<TemporaryDatabase> ReleasedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        await using (var context = database.CreateDbContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("AddAttachments");
        }

        var areas = _areas.Select(area =>
            $"('{area.Id}', '{area.Name}', {Text(area.Parent)}, 0, 1, 1, 1, {(area.Archived ? 1 : 0)}, {(area.Deleted ? "2" : "NULL")})");
        var pages = _pages.Select(page =>
            $"('{page.Id}', '{page.Title}', {Text(page.Parent)}, {Text(page.Area)}, 0, 0, 1, 1, 1, {(page.Archived ? 1 : 0)}, {(page.Deleted ? "2" : "NULL")})");
        TemporaryDatabase.Execute(database.Location.DatabasePath, $"""
            INSERT INTO Areas (Id, Name, ParentId, Colour, CreatedAt, UpdatedAt, Revision, IsArchived, DeletedAt) VALUES {string.Join(", ", areas)};
            INSERT INTO Pages (Id, Title, ParentId, AreaId, DocumentType, Width, CreatedAt, UpdatedAt, Revision, IsArchived, DeletedAt) VALUES {string.Join(", ", pages)};
            """);
        return database;
    }

    private static string Id(int number) => $"0193A1B2-0000-7000-8000-{number:000000000000}";

    private static string Text(string? value) => value is null ? "NULL" : $"'{value}'";
}
