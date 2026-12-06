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
- [Design](DESIGN.md): how the app looks, and why
- [Decision records](docs/decisions/)
- [AGENTS.md](AGENTS.md): working rules for contributors and AI coding agents

## Development

Development happens in a VS Code Dev Container, which provides the .NET 10 SDK, Node.js, the GitHub CLI and Claude Code. You don't need any of them installed on your own machine.

### Prerequisites

- [VS Code](https://code.visualstudio.com/) with the [Dev Containers](https://marketplace.visualstudio.com/items?itemName=ms-vscode-remote.remote-containers) extension
- Docker or Podman
- To run the Electron shell on your desktop: Node.js 26 (see `shell/.node-version`). .NET is not needed there.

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

### Build and test

In the container's terminal, from the repository folder:

```sh
dotnet build
dotnet test
```

`dotnet test` runs every .NET test project: Core, Data, UI components, the host and the architecture rules.

### The browser development loop

Day to day, run the host on its own and use it in a browser on your machine, with hot reload and the browser's developer tools:

```sh
dotnet watch --project src/Avysen.Host
```

Then open <http://localhost:5180>. Port 5180 is forwarded from the container. In the Development environment the host signs the browser in for you through `/dev/sign-in`; that sign-in is compiled only into Debug builds. Data goes to `~/.local/share/avysen` inside the container.

### Sample data

To try the app with realistic data, fill a separate data directory with synthetic areas, tasks and captures, then point the host at it:

```sh
dotnet run --project tools/Avysen.SampleData -- --data ~/avysen-sample --tasks 2000
Avysen__DataDirectory=~/avysen-sample dotnet watch --project src/Avysen.Host
```

`--tasks` takes up to 10,000, the size of the performance test dataset, and `--seed` picks a different but repeatable set. The generator only writes to a database with no areas, tasks or captures in it, so it never mixes with your own data. Everything it writes is invented.

### Running the Electron shell

The shell needs a desktop, which the container doesn't have, so it runs on your own machine with a host published from the container:

1. In the container, in `shell/`: `npm run host`. This publishes a self-contained host into `shell/host/`.
2. On your desktop, in the repository's `shell/` folder: `npm ci`, then `npm start`. This builds the shell and opens Avysen with that host.

Run `npm run host` again after changing the host. The shell's own checks run in the container:

```sh
cd shell
npm test                          # type check and unit tests (after npm run host)
npm run build
xvfb-run -a npm run test:e2e      # Playwright smoke test of the real Electron app
```

The smoke test drives Electron under Xvfb, which the container image installs.

### Packages and releases

- The Packages workflow builds the Flatpak and both Windows installers on `main`, and on pull requests that change packaging. Download them from the run's artifacts.
- The Flatpak builds from sources pinned in `packaging/flatpak/generated/`. After changing a NuGet or npm dependency, the .NET SDK or Electron, regenerate them in the container with `node packaging/flatpak/generate-sources.mjs` and commit the result.
- Releases follow [docs/releasing.md](docs/releasing.md).

## Licence

[Apache License 2.0](LICENSE).
