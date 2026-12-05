# 0013: Data protection keys are held in memory

- Status: Accepted
- Date: 2026-12-05
- Issue: #52

## Context

ASP.NET Core data protection protects Blazor's prerendered and persisted component state and the antiforgery tokens. Unconfigured, it keeps its key ring outside the data directory, unencrypted: in `~/.aspnet/DataProtection-Keys` on Linux, and in the user profile on Windows. Inside the Flatpak that folder isn't available. Uninstalling Avysen wouldn't remove these files, and the behaviour differs between platforms.

Nothing these keys protect needs to outlive the host process. The host serves one window, and its session cookie is a random token that ends with the process ([0007](0007-launch-secret-and-session.md)). Pausing and resuming circuits across sleep happens within one process. A new host process needs a new launch, so any page the old process served has to load again anyway.

## Decision

- The host keeps the key ring in memory for the life of the process. It sets `KeyManagementOptions.XmlRepository` to a small in-memory repository, so whatever uses the key ring never reads or writes keys on disk.
- `UseEphemeralDataProtectionProvider` alone is not enough: it replaces the provider, but data protection's start-up service still creates and writes the default key ring.
- The key manager's warning that keys are stored unencrypted doesn't apply, so that logger is filtered to errors.

## Consequences

- Data protection writes nothing to disk, inside or outside the data directory, on every platform and in the Flatpak.
- Anything protected becomes unreadable when the host stops. The session already ends there, so users see no change. Restarting `dotnet watch` signs the browser in again.
- If a feature later needs protected data to outlive the process, it will need a key ring in the data directory and a new decision.
- A test starts the host with an empty temporary home folder, serves the page and checks that the folder stays empty.
