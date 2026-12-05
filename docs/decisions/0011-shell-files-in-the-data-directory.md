# 0011: The shell keeps its files in the data directory

- Status: Proposed
- Date: 2026-12-04
- Issue: #13

## Context

Electron writes its browser profile (cookies, caches, local storage) to a per-user folder that, by default, it names after the package and places in the roaming profile on Windows. The shell now also needs a little state of its own, such as whether it has shown the notice that closing the window keeps Avysen in the tray. And Electron's single-instance lock is held on that same folder.

## Decision

- The shell sets Electron's `userData` folder to `shell/` inside the data directory, before anything else uses it. Electron's profile and the shell's state live there.
- The shell's state is a small JSON file, `shell/state.json`, written whole and replaced in one step. A missing or unreadable file means the defaults. It holds only what the shell needs before or without the host; settings that belong to the user live in the database.
- The single-instance lock is therefore held per data directory: one copy of Avysen runs per data directory.

## Consequences

- Everything Avysen writes is in one folder, which the Flatpak keeps in the app's own data folder and Windows keeps in local, not roaming, app data.
- Tests and development runs that set `Avysen__DataDirectory` get their own profile, state and lock, so they never touch or block the installed app.
- Backups cover the database and attachments, not `shell/`; losing it only shows the tray notice again.
