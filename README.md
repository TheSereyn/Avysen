# Avysen

Avysen is a personal, local-first desktop app for Linux and Windows. Today it captures thoughts, manages tasks and holds your pages. It's growing into one place for tasks, projects, documents and a calendar.

> **Status:** early development. Releases are pre-releases: expect rough edges, and keep your own copy of anything important.

## What works now

- **Quick capture.** Press Ctrl+Alt+Space from anywhere, or use the tray, to send a thought to the Inbox.
- **Inbox.** Turn captures into tasks or pages, or discard them.
- **Tasks.** Status, priority, due date and time, notes and subtasks, in Today, Upcoming, Overdue, Waiting and All tasks views.
- **Areas.** Group tasks into nested areas, each with a colour.
- **Pages.** Write pages in one nested tree; they save as you type. Format with Markdown shortcuts or the slash menu, and add tables, images and files. Each page has a width and a document type with a starter template.
- **Live tasks in pages.** Show a filtered task list or a single task inside a page, and tick tasks there.
- **Links and backlinks.** Type `[[` to link to a page or an area; each page lists the pages that link to it.
- **Markdown export.** Save a page as a Markdown file.
- **Backups.** Every day, before an upgrade and on demand, with restore in Settings. They include attachments unless you leave them out.

Everything stays on your machine, in a SQLite database and a folder of attachments. There's no account, no server and no telemetry.

## What's planned

In order: projects with boards, a calendar with reminders, optional AI capture on a local model, and search and dashboards. None of these exist yet. The [product scope](docs/product.md) describes the app they lead to, and the [milestones](https://github.com/TheSereyn/Avysen/milestones) show progress.

## Install

Download a pre-release from the [releases page](https://github.com/TheSereyn/Avysen/releases):

- **Linux (x86_64):** the Flatpak, made for KDE Plasma on Wayland. Install it with `flatpak install --user <file>.flatpak`.
- **Windows 10 and 11 (x64 and arm64):** the installer for your processor. It isn't signed yet, so Windows may warn you before running it.

`SHA256SUMS` lists a checksum for each file.

## Built with

C# on .NET 10, Blazor, SQLite and Electron. See [docs/architecture.md](docs/architecture.md), which also covers parts not built yet.

## Documentation

- [Product scope](docs/product.md): goals, MVP scope and the core workflows
- [Architecture](docs/architecture.md): technical design and conventions
- [Contributing](CONTRIBUTING.md) and [reporting a security problem](SECURITY.md)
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

`dotnet test` runs every .NET test project: Core, Data, UI components, the host, the architecture rules, and the end-to-end tests in Chromium. The first run downloads Chromium for Playwright.

`dotnet build` also bundles the document editor in `editor/`, installing its npm packages first when its lock file has changed. The editor's own checks run in `editor/` with `npm test`.

### The browser development loop

Day to day, run the host on its own and use it in a browser on your machine, with hot reload and the browser's developer tools:

```sh
dotnet watch --project src/Avysen.Host
```

Then open <http://localhost:5180>. Port 5180 is forwarded from the container. In the Development environment the host signs the browser in for you through `/dev/sign-in`; that sign-in is compiled only into Debug builds. Data goes to `~/.local/share/avysen` inside the container.

### Sample data

To try the app with realistic data, fill a separate data directory with synthetic areas, tasks, captures and pages, then point the host at it:

```sh
dotnet run --project tools/Avysen.SampleData -- --data ~/avysen-sample --tasks 2000 --pages 2000
Avysen__DataDirectory=~/avysen-sample dotnet watch --project src/Avysen.Host
```

`--tasks` takes up to 10,000, the size of the performance test dataset, and `--pages` takes up to 10,000 and makes a tree of pages several levels deep, some of them in areas, and `--seed` picks a different but repeatable set. The generator only writes to a database with no areas, tasks, captures or pages in it, so it never mixes with your own data. Everything it writes is invented.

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

- The Packages workflow builds the Flatpak and both Windows installers for each release, and when run by hand. Download them from the run's artifacts.
- The Flatpak builds from sources pinned in `packaging/flatpak/generated/`. After changing a NuGet or npm dependency, the .NET SDK or Electron, regenerate them in the container with `node packaging/flatpak/generate-sources.mjs` and commit the result.
- Releases follow [docs/releasing.md](docs/releasing.md).

## Licence

[Apache License 2.0](LICENSE). Software from other projects that ships with Avysen is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
