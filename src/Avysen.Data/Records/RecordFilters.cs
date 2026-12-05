using System.Linq.Expressions;
using Avysen.Core.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Records;

/// <summary>
/// Named query filters that hide deleted and archived records from every query by default. Each
/// can be switched off on its own, for the Trash and Archive views.
/// </summary>
public static class RecordFilters
{
    public const string Deleted = "Deleted";

    public const string Archived = "Archived";

    /// <summary>Includes deleted records, still hiding archived ones unless that filter is also off.</summary>
    public static IQueryable<T> IncludingDeleted<T>(this IQueryable<T> query) where T : Record =>
        query.IgnoreQueryFilters([Deleted]);

    /// <summary>Includes archived records, still hiding deleted ones unless that filter is also off.</summary>
    public static IQueryable<T> IncludingArchived<T>(this IQueryable<T> query) where T : Record =>
        query.IgnoreQueryFilters([Archived]);

    internal static void Apply(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            // Filters go on the root of a type hierarchy only.
            if (!typeof(Record).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null)
            {
                continue;
            }

            var record = Expression.Parameter(entityType.ClrType, "record");
            var notDeleted = Expression.Lambda(
                Expression.Equal(Expression.Property(record, nameof(Record.DeletedAt)), Expression.Constant(null, typeof(DateTimeOffset?))),
                record);
            var notArchived = Expression.Lambda(
                Expression.Not(Expression.Property(record, nameof(Record.IsArchived))),
                record);

            var builder = modelBuilder.Entity(entityType.ClrType);
            builder.HasQueryFilter(Deleted, notDeleted);
            builder.HasQueryFilter(Archived, notArchived);
            builder.Property(nameof(Record.Revision)).IsConcurrencyToken();
            builder.Property(nameof(Record.Id)).HasValueGenerator<UuidV7Generator>();
            builder.Ignore(nameof(Record.IsDeleted));
        }
    }
}
