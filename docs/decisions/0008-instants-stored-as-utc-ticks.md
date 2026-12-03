# 0008: Instants are stored as UTC ticks

- Status: Proposed
- Date: 2026-12-03
- Issue: #10

## Context

[0005](0005-time-storage.md) stores instants in UTC as `DateTimeOffset`, but doesn't say how they are written to SQLite. EF Core's SQLite provider writes `DateTimeOffset` as text with a variable-length fraction and an offset. SQLite can't sort or compare that reliably, and EF Core refuses to translate ordering or comparisons on it. Views like Today, Upcoming and Overdue need exactly those queries in the database.

## Decision

- Every `DateTimeOffset` property is stored as an `INTEGER` holding its UTC ticks (`DateTimeOffset.UtcTicks`), and read back with a zero offset.
- A model-wide convention in `AvysenDbContext.ConfigureConventions` applies this through `UtcTicksConverter`, so no entity configures it one property at a time.
- `DateOnly` and `TimeOnly` keep EF Core's default fixed-format text, which sorts correctly.

## Consequences

- Range queries and ordering on instants run in SQLite.
- Values read back are always UTC. The UI converts them to the user's zone for display, as docs/architecture.md already requires.
- In `sqlite3` the columns show as large integers rather than readable dates.
- Changing this later would need a data migration, so it is fixed from the first migration.
