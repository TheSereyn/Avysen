# 0014: Core services reach the database through feature stores

- Status: Accepted
- Date: 2026-12-05
- Issue: #20

## Context

Application services live in `Avysen.Core`, and Core references nothing else in the solution, so a service can't use the DbContext in `Avysen.Data`. The architecture also rules out a generic repository. Every feature in this slice needs a way for its services to read and write records, and for a stale save to reach the UI as a conflict it can show.

## Decision

- Each feature has one store interface in Core, next to its service, such as `IAreaStore` in `Core/Areas`. Its methods are shaped by the feature's use cases (load the tree, add, save, move), not generic CRUD.
- Data implements each store with EF Core. Every store method creates its own DbContext from `IDbContextFactory` and is one short transaction, so a command that touches several records is one store method.
- Services in Core hold the rules and call the store. Razor components call the services. The host registers each store against its interface.
- Saving a record with a stale revision raises `RecordConflictException`, a Core type, so services and the UI can catch it without referencing EF Core.
- The DbContext sets every record's common fields when it saves: a UUID v7 ID from its `TimeProvider` when the record is added, the created and updated times, and the revision. If the save fails, the times and revision go back to what they were.

## Consequences

- Rules can be unit-tested in Core with a simple fake store; stores are tested in Data against a real SQLite file.
- Each feature adds an interface and an implementation, a little more code than calling a DbContext directly.
- Store interfaces must stay feature-specific. One that grows generic `Get`, `Add` and `Update` methods for every type is the generic repository this design rules out.
