using Avysen.Data.Database;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Avysen.Data.Records;

/// <summary>
/// The one generator of record IDs: a UUID v7 from the context's <see cref="TimeProvider"/>, given to a
/// record when it is added without an ID. IDs sort by creation time to the millisecond; within one
/// millisecond their order is random.
/// </summary>
internal sealed class UuidV7Generator : ValueGenerator<Guid>
{
    public override bool GeneratesTemporaryValues => false;

    public override Guid Next(EntityEntry entry) =>
        Guid.CreateVersion7(((AvysenDbContext)entry.Context).TimeProvider.GetUtcNow());
}
