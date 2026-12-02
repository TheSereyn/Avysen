# Avysen

Avysen is a personal, local-first desktop app that brings tasks, projects, documents and a calendar together in one place. Capture anything quickly, organise it later, and see the same task in its project, on a board, inside a document and on your agenda.

> **Status:** early development, working towards the MVP. Not ready for use. There are no releases yet.

## Principles

- **Local first.** Everything runs on your machine. No account, no server, no telemetry. Your data is a SQLite database and an attachments folder, with automatic backups and Markdown export.
- **One record, many places.** Tasks, pages, projects and events are linked records, not copies.
- **Capture first, organise later.** A global quick capture box, an Inbox, and optional local AI that splits a brain-dump into suggested items for you to approve.
- **A resident desktop app.** Tray icon, background reminders and backups, keyboard first.

## Platforms

- Linux: Flatpak (primary, KDE Plasma on Wayland), AppImage (best effort)
- Windows 10 and 11: x64 and arm64

## Built with

C# on .NET 10, Blazor, SQLite, Electron, Tiptap and llama.cpp. See [docs/architecture.md](docs/architecture.md).

## Documentation

- [Product scope](docs/product.md): goals, MVP scope and the core workflows
- [Architecture](docs/architecture.md): technical design and conventions
- [Decision records](docs/decisions/)
- [AGENTS.md](AGENTS.md): working rules for contributors and AI coding agents

## Development

Open the repository in VS Code and choose **Reopen in Container**. Setup and build instructions will be added with the walking skeleton.

## Licence

[Apache License 2.0](LICENSE).
