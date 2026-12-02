# 0002: Local data in SQLite through EF Core

- Status: Accepted
- Date: 2026-12-02

## Context

All data stays on the user's machine, must survive upgrades and must be easy to back up and restore.

## Decision

- One SQLite database (WAL mode) plus a content-addressed attachments folder in the app's data directory.
- EF Core with code-first migrations. Raw parameterised SQL only for FTS5 search and measured hot paths.
- Every record has a UUID v7 ID, created and updated times, a revision number for optimistic concurrency, an archived flag and a deleted time.
- Migrations run at start-up after an automatic backup; a failed migration restores that backup.

## Consequences

- Each release must upgrade databases from every earlier released version, tested in CI.
- Data tests run against real SQLite files, not an in-memory provider.
- Sync is not designed yet; the common fields keep it possible without building it now.