using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Avysen.Data.Database;

/// <summary>Stores a <see cref="DateTimeOffset"/> as its UTC ticks and reads it back in UTC.</summary>
public sealed class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
    value => value.UtcTicks,
    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
