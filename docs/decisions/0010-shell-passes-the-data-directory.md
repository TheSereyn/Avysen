# 0010: The shell passes the data directory to the host

- Status: Proposed
- Date: 2026-12-04
- Issue: #12

## Context

The host resolves the data directory, which holds the database, backups and logs (docs/architecture.md). The shell needs the same folder for Open logs, including when the host fails before it can report anything. If shell and host each worked it out separately, they could disagree, for example when `Avysen:DataDirectory` is set in `appsettings.json`.

## Decision

- The shell resolves the data directory with the same platform rules as the host (`shell/src/dataDirectory.ts` mirrors `Avysen.Host/Storage/DataDirectory.cs`, and their tests use the same cases). It passes the folder to the host in the `Avysen__DataDirectory` environment variable.
- The shell honours `Avysen__DataDirectory` if it is already set, so one setting moves the data for both processes.
- With the shell in charge, `Avysen:DataDirectory` in `appsettings.json` only applies when the host runs on its own (`dotnet run`, `dotnet watch`, tests).

## Consequences

- Open logs always opens the folder the host writes to, even if the host never started.
- The platform rules live in two places, C# and TypeScript. A change to one must change the other, and both test suites hold the same cases.
- The control channel doesn't change.
