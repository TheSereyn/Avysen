using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avysen.Core.Pages;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Database;

/// <summary>
/// Upgrades a database made by each released version, committed in UpgradeFixtures, to the current
/// schema, and checks that nothing in it is lost. See UpgradeFixtures/README.md.
/// </summary>
public partial class UpgradeTests
{
    private static readonly string _fixtureFolder = Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures");

    /// <summary>
    /// Columns a migration moved into another form, which a test of their own checks: each page's Area became an
    /// entry in AreaPages (decision 0026), which <see cref="Every_page_keeps_exactly_the_areas_it_had"/> checks.
    /// </summary>
    private static readonly HashSet<(string Table, string Column)> _moved = [("Pages", "AreaId")];

    public static IEnumerable<string> Fixtures() =>
        Directory.EnumerateFiles(_fixtureFolder, "avysen-*.db").Select(Path.GetFileName).Order()!;

    [Test]
    public async Task Every_released_version_has_a_fixture()
    {
        var metainfo = XDocument.Load(Path.Combine(RepositoryRoot(), "packaging", "flatpak", "com.thesereyn.Avysen.metainfo.xml"));
        var released = metainfo.Descendants("release").Select(release => (string)release.Attribute("version")!).ToList();

        await Assert.That(released).IsNotEmpty();
        foreach (var version in released)
        {
            await Assert.That(File.Exists(Path.Combine(_fixtureFolder, $"avysen-{version}.db")))
                .IsTrue().Because($"a database made by {version} must be committed in UpgradeFixtures");
        }
    }

    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task A_released_database_upgrades_to_the_current_schema(string fixture)
    {
        using var database = DatabaseFrom(fixture);

        await database.CreateMigrator().MigrateAsync();

        await using var context = database.CreateDbContext();
        await Assert.That(await context.Database.GetPendingMigrationsAsync()).IsEmpty();
        await Assert.That(await context.Database.GetAppliedMigrationsAsync()).IsEquivalentTo(context.Database.GetMigrations());
    }

    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task Upgrading_keeps_every_row_and_value(string fixture)
    {
        using var database = DatabaseFrom(fixture);
        var before = ReadAllRows(database.Location.DatabasePath);
        await Assert.That(before.Values.Sum(rows => rows.Count)).IsGreaterThan(0).Because("a fixture must hold synthetic data");

        await database.CreateMigrator().MigrateAsync();

        var after = ReadAllRows(database.Location.DatabasePath);
        foreach (var (table, rows) in before)
        {
            await Assert.That(after.ContainsKey(table)).IsTrue().Because($"table {table} must still exist");
            var upgraded = after[table].ToDictionary(row => row["Id"]!);
            foreach (var row in rows)
            {
                await Assert.That(upgraded.ContainsKey(row["Id"]!)).IsTrue().Because($"row {row["Id"]} of {table} must still exist");
                foreach (var (column, value) in row.Where(cell => !_moved.Contains((table, cell.Key))))
                {
                    await Assert.That(upgraded[row["Id"]!].GetValueOrDefault(column)).IsEqualTo(value)
                        .Because($"{table}.{column} of row {row["Id"]} must keep its value");
                }
            }
        }
    }

    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task The_current_model_reads_every_upgraded_record(string fixture)
    {
        using var database = DatabaseFrom(fixture);
        var before = ReadAllRows(database.Location.DatabasePath);
        int Rows(string table) => before.TryGetValue(table, out var rows) ? rows.Count : 0;

        await database.CreateMigrator().MigrateAsync();

        // Reading every record through EF Core checks each value converts back, such as enums, dates and instants.
        await using var context = database.CreateDbContext();
        var records = new List<Core.Records.Record>();
        await CheckAsync(context.Settings, Rows("Settings"));
        await CheckAsync(context.Areas, Rows("Areas"));
        await CheckAsync(context.Tasks, Rows("Tasks"));
        await CheckAsync(context.TaskActivity, Rows("TaskActivity"));
        await CheckAsync(context.Captures, Rows("Captures"));
        await CheckAsync(context.CaptureOutputs, Rows("CaptureOutputs"));
        await CheckAsync(context.Pages, Rows("Pages"));
        await CheckAsync(context.PageContents, Rows("PageContents"));
        await CheckAsync(context.Links, Rows("Links"));
        await CheckAsync(context.Attachments, Rows("Attachments"));
        // Upgrading from before Areas held pages makes this table's rows, so they are counted afterwards.
        await CheckAsync(context.AreaPages, int.Parse(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages").Single(), System.Globalization.CultureInfo.InvariantCulture));
        foreach (var record in records)
        {
            await Assert.That(record.Id).IsNotEqualTo(Guid.Empty);
            await Assert.That(record.Revision).IsGreaterThan(0);
            await Assert.That(record.UpdatedAt).IsGreaterThanOrEqualTo(record.CreatedAt);
        }

        async Task CheckAsync<T>(DbSet<T> set, int expected) where T : Core.Records.Record
        {
            var read = await set.IgnoreQueryFilters().ToListAsync();
            await Assert.That(read.Count).IsEqualTo(expected).Because($"every {typeof(T).Name} row must be read");
            records.AddRange(read);
        }
    }

    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task Every_page_keeps_exactly_the_areas_it_had(string fixture)
    {
        using var database = DatabaseFrom(fixture);
        var before = ReadAllRows(database.Location.DatabasePath);
        var hadAreas = before.TryGetValue("Pages", out var pageRows)
            ? pageRows.Where(row => row.GetValueOrDefault("AreaId") is not null).ToDictionary(row => Guid.Parse((string)row["Id"]!), row => Guid.Parse((string)row["AreaId"]!))
            : [];
        if (Version.Parse(Path.GetFileNameWithoutExtension(fixture)["avysen-".Length..]) >= new Version(0, 3, 0))
        {
            await Assert.That(hadAreas).IsNotEmpty().Because("a fixture from a release with pages must hold pages in Areas");
        }

        await database.CreateMigrator().MigrateAsync();

        // Archived and deleted Areas count too, so the Areas are worked out from the entries rather than listed.
        var store = new Data.Pages.PageStore(database);
        var pages = await store.ListAllAsync();
        var entries = await store.ListAreaEntriesForPagesAsync(pages.Select(page => page.Id).ToList());
        foreach (var page in pages)
        {
            var areas = AreaMembership.AreasOf(page.Id, pages, entries).Keys.ToList();
            await Assert.That(areas).IsEquivalentTo(hadAreas.TryGetValue(page.Id, out var area) ? [area] : new List<Guid>())
                .Because($"page {page.Id} must be in exactly the Areas it was in");
        }
    }

    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task Every_page_a_released_version_saved_opens(string fixture)
    {
        using var database = DatabaseFrom(fixture);
        await database.CreateMigrator().MigrateAsync();

        await using var context = database.CreateDbContext();
        var contents = await context.PageContents.IgnoreQueryFilters().ToListAsync();

        // Every release since the first with pages has a page holding its every-node.json.
        if (Version.Parse(Path.GetFileNameWithoutExtension(fixture)["avysen-".Length..]) >= new Version(0, 3, 0))
        {
            await Assert.That(contents.Any(content => content.Json.Contains("Planting plan", StringComparison.Ordinal))).IsTrue()
                .Because("a fixture must hold a page with every node and mark");
        }

        foreach (var content in contents)
        {
            await Assert.That(() => PageService.ReadContent(content)).ThrowsNothing().Because($"page {content.Id} must open");
        }
    }

    private static TemporaryDatabase DatabaseFrom(string fixture)
    {
        var database = new TemporaryDatabase();
        Directory.CreateDirectory(Path.GetDirectoryName(database.Location.DatabasePath)!);
        File.Copy(Path.Combine(_fixtureFolder, fixture), database.Location.DatabasePath);
        return database;
    }

    /// <summary>Every row of every application table, keyed by table name, read without EF Core.</summary>
    private static Dictionary<string, List<Dictionary<string, object?>>> ReadAllRows(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\'";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var rows = new Dictionary<string, List<Dictionary<string, object?>>>();
        foreach (var table in tables)
        {
            if (!SafeName().IsMatch(table))
            {
                throw new InvalidOperationException($"Unexpected table name {table}.");
            }

            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            using var reader = command.ExecuteReader();
            var tableRows = new List<Dictionary<string, object?>>();
            while (reader.Read())
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                tableRows.Add(row);
            }

            rows[table] = tableRows;
        }

        return rows;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Avysen.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Avysen.slnx was not found above {AppContext.BaseDirectory}.");
    }

    [GeneratedRegex("^[A-Za-z0-9_]+$")]
    private static partial Regex SafeName();
}
