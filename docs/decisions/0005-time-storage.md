# 0005: How dates, times and zones are stored

- Status: Accepted
- Date: 2026-12-02

## Context

Events, reminders and repeating items must stay correct across time zones and daylight saving changes, and date-only items must not shift.

## Decision

- Instants are stored in UTC. A timed event also stores the IANA zone it was booked in.
- Repeat rules keep their local time and zone; each occurrence is computed to UTC.
- All-day events and date-only due dates are plain dates with no zone.
- Built-in .NET types only: `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeZoneInfo` with IANA IDs and `TimeProvider`.
- One time module in Core owns daylight saving rules: a skipped local time moves forward; an ambiguous one takes the earlier offset.

## Consequences

- No code reads the system clock directly; tests use `FakeTimeProvider`.
- CI tests repeat rules across month ends, leap years and daylight saving changes in at least two zones.