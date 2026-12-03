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

Development happens in a VS Code Dev Container, which provides the .NET 10 SDK, Node.js, the GitHub CLI and Claude Code. You don't need any of them installed on your own machine.

### Prerequisites

- [VS Code](https://code.visualstudio.com/) with the [Dev Containers](https://marketplace.visualstudio.com/items?itemName=ms-vscode-remote.remote-containers) extension
- Docker or Podman

### Open the repository in the container

1. Open the repository folder in VS Code.
2. Choose **Reopen in Container** when prompted, or run **Dev Containers: Reopen in Container** from the Command Palette.

The first build takes a few minutes. Later starts reuse the built container. To pick up a newer .NET SDK or tool versions, run **Dev Containers: Rebuild Without Cache**.

### Using Podman

The configuration works with Docker or Podman. To use Podman, set `"dev.containers.dockerPath": "podman"` in your VS Code user settings.

### Without VS Code

The [Dev Container CLI](https://github.com/devcontainers/cli) builds and runs the same container from a terminal. It needs Node.js on your machine. From the repository folder:

```sh
npx @devcontainers/cli up --workspace-folder .
npx @devcontainers/cli exec --workspace-folder . bash
```

With Podman, add `--docker-path podman` to both commands. The CLI does not forward ports.

### Claude Code

The container includes Claude Code, both in VS Code and as the `claude` command in the terminal. The first time, run `claude` in the container's terminal and sign in. If the browser doesn't hand the sign-in back to the container, copy the login URL it prints into your browser, then paste the code back into the terminal.

Your sign-in and Claude Code settings are kept in a volume, so they survive rebuilds of the container. Conversations and settings from Claude Code on your own machine are not shared with the container.

### Ports

Port 5180 is forwarded from the container, for running the host with `dotnet watch` and opening it in a browser on your machine.

## Licence

[Apache License 2.0](LICENSE).
