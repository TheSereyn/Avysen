# 0001: Electron shell over a .NET host serving Blazor Interactive Server

- Status: Accepted
- Date: 2026-12-02

## Context

Avysen is a resident desktop app for Linux (KDE Plasma on Wayland) and Windows. It needs a window that appears at once, a tray icon, native notifications, a global capture shortcut and background services that keep running with the window closed. Application logic should be in C#.

## Decision

- Avysen runs as two processes. An Electron shell (TypeScript) owns windows, tray, notifications, single instance, global shortcut, start on login and external links. A .NET 10 host owns all data, logic and background services.
- The host serves the UI as Blazor in Interactive Server render mode, over Kestrel bound to 127.0.0.1 on a random port, to the Electron window only.
- The two communicate over a small control channel of newline-delimited JSON on the host's stdin and stdout.
- Razor components call application services directly. There is no HTTP API layer between UI and services.

## Consequences

- The shell has no application logic and never touches the database.
- The local endpoint must be locked down: launch secret exchanged for a session cookie, Host and Origin checks, strict CSP.
- Components can live for hours, so DbContexts are created per operation, never held by a circuit.
- Sleep and resume must pause and resume the circuit, with `[PersistentState]` for state that must survive.