# Instructions for agents

Avysen is a personal, local-first desktop app for Linux and Windows that will bring tasks, projects, documents and a calendar together. Read [docs/product.md](docs/product.md) for scope and [docs/architecture.md](docs/architecture.md) for the technical design before making non-trivial changes, and [DESIGN.md](DESIGN.md) before changing anything the user sees. They, the decision records in [docs/decisions/](docs/decisions/) and the GitHub issues are the source of truth.

## Public repository rules

- This repository is public. Everything committed, and every issue, comment and pull request, must be fit for anyone to read.
- Document only what is established in this repository or its issues. Do not refer to other projects, private research or private conversations.
- Use synthetic data only, in tests, fixtures, screenshots and examples. Never commit real personal data, secrets, keys or tokens.
- Logs must not contain document content or personal data by default.

## Private work

Work in progress stays private until the maintainer approves it.

- Put disposable files, such as temporary scripts and command output, in a temporary folder outside the repository.
- Put research, prototypes, plans, drafts and rejected ideas worth keeping in `.local/`, which git ignores. Never force-add it.
- An item reaches an issue, a comment, a tracked file or a pushed branch only when the maintainer approves that item. Approving one does not approve the next.
- Approval to build an issue covers its commits, branch and pull request.
- Write a clean version for the public: the decision, the reason and the acceptance criteria. Do not quote or link to private notes.

## Stack

- C# 14 on .NET 10 LTS. Nullable on, warnings as errors, file-scoped namespaces, central package management with lock files, SDK pinned in `global.json`.
- Blazor in Interactive Server render mode, hosted by ASP.NET Core in the .NET host.
- Electron shell in TypeScript. SQLite through EF Core. Tiptap for the document editor. llama.cpp's llama-server with Microsoft Agent Framework for local AI.
- Tests: TUnit on Microsoft.Testing.Platform, bUnit, Playwright.

## Architecture rules

- **Two processes.** The Electron shell owns windows, tray, notifications, single instance, global shortcut and start on login. It has no application logic and never touches the database. The .NET host owns all data, logic and background services.
- **Control channel.** Shell and host talk only through the fixed set of newline-delimited JSON messages on the host's stdin and stdout. Adding a message type is a design change.
- **Project references.** `Avysen.Core` references nothing. `Avysen.Data` and `Avysen.UI` reference only Core. `Avysen.Host` composes everything. UI never references Data. An architecture test enforces this.
- **No API layer.** Razor components call application services in Core directly.
- **Feature folders.** Organise by feature (Tasks, Projects, Pages, Calendar, Capture, Search, Backup, AI), not by technical layer. Build a feature top to bottom.
- **Plain services.** Built-in DI and explicit use-case methods. No generic repository, mediator, command bus, CQRS or event sourcing.
- **Data access.** A new DbContext per operation from `IDbContextFactory`; never hold one for a circuit or component. Each command is one short transaction. Optimistic concurrency on the revision number; conflicts are shown, never overwritten.
- **Records.** Every record has a UUID v7 ID, created and updated times, revision, archived flag and deleted time. The domain task type is `WorkTask`.
- **Time.** Inject `TimeProvider`; never read the system clock in logic. Instants in UTC, timed events with their IANA zone, all-day and date-only values as `DateOnly`. Daylight saving rules live only in the Core time module.
- **Migrations.** Code-first EF Core migrations. Every migration must upgrade data from every released version without loss, and a backup is taken before migrating.
- **AI.** AI returns typed proposals and never writes data. Accepted proposals go through the normal application services.
- **Security.** Kestrel binds to 127.0.0.1 only. Keep the launch secret, session cookie, Host and Origin checks and strict CSP intact. Electron: sandboxed renderer, context isolation on, Node integration off, minimal preload.
- **Prefer .NET built-ins** listed in the architecture document over libraries.

## Visual design

[DESIGN.md](DESIGN.md) says how the app looks.

- Build screens from the shared components in `src/Avysen.UI/Components`. If none fits, add one and describe it in DESIGN.md.
- Use the design tokens. Never write a colour, font size or radius of your own.
- No inline styles: the Content Security Policy blocks them.
- Check light and dark, 640 × 480, and the keyboard.

## JavaScript islands

C# is the default. JavaScript or TypeScript is allowed only in:

1. the Electron shell (`shell/`),
2. the document editor island (`editor/`), and
3. small UI interop helpers that Blazor cannot do (drag and drop, focus, clipboard).

Islands hold no application logic, call .NET through JS interop, and never call the host over HTTP. No JavaScript UI frameworks or component, grid, calendar or chart libraries; views are Razor and CSS. All TypeScript is bundled with esbuild into files served by the app, with no CDN, runtime downloads or inline scripts.

## Dependencies and decisions

- Any new third-party dependency (.NET or npm) needs a decision record in `docs/decisions/` and the maintainer's approval.
- A change that alters the architecture, data format or a security rule needs a decision record, and `docs/architecture.md` is updated in the same pull request.

## Work items

- Work is delivered in vertical slices. Each slice is a GitHub milestone with a parent issue holding its acceptance scenarios; sub-issues are the units of work.
- Every slice ends with an installable app: Flatpak and Windows x64 and arm64 installers, upgrading the previous slice's data safely.
- Work from an issue. Read its acceptance criteria and the parent slice issue before starting. If the criteria are unclear or wrong, say so before building.
- Create a work item from the Work item template, as a sub-issue of its slice and in its milestone. Give it one `type:` label and the `area:` labels that apply. Bugs use the Bug template and the `bug` label instead of a `type:` label.
- Add `needs-decision` to an issue that is blocked on the maintainer.
- Only build the infrastructure the current issue needs. Unfinished navigation stays hidden; no placeholder screens.

## Testing

- Add tests at every layer a change touches: TUnit for Core and Data, bUnit for components, Playwright for workflows.
- Data tests use a temporary real SQLite file per test, never an in-memory substitute.
- Time-dependent logic is tested with `FakeTimeProvider`, including daylight saving boundaries.
- Before opening or updating a pull request, run `dotnet build` and `dotnet test`, plus `npm test` in any TypeScript folder you changed. Report failures honestly; never skip or disable a test to get green.

## Branches and pull requests

- Branch names describe the change: `feature/<short-description>` or `fix/<short-description>`, with the issue number when there is one, such as `feature/12-quick-capture-window` or `fix/31-reminder-duplicates`. Use `docs/` or `chore/` for documentation or maintenance. Never use a session, thread or tool ID in a branch name.
- PR titles are short, plain descriptions of the outcome, such as "Add quick capture window".
- The PR description says what changed, why, how it was checked, and links the issue with `Closes #N`. Follow the pull request template.
- One logical change per PR, small enough to review in one sitting. Open it as a draft until it is ready for review.
- CI tests pull requests on Linux. Add the label `test:all-platforms` to one that changes the shell, file handling, backups or packaging, to test it on Windows too. Run CI by hand on `main` at the end of a sprint, for all three platforms. A release's pull request, on a branch named `chore/release-X.Y.Z`, is tested on all three and builds the packages.
- CI must be green before review. Never merge, tag a release or publish without the maintainer's approval.

## Commands

Run from the repository root in the Dev Container unless a folder is named.

```sh
# Build, test and format
dotnet build
dotnet test
dotnet format --verify-no-changes
node packaging/check-version.mjs             # the version agrees everywhere

# Run
dotnet watch --project src/Avysen.Host       # browser loop on http://localhost:5180
dotnet run --project tools/Avysen.SampleData -- --data <dir> --tasks 2000   # synthetic data in an empty data directory

# Editor island (in editor/); dotnet build runs npm ci and the bundle when they are out of date
npm test                                     # type check and unit tests
npm run build                                # bundle into src/Avysen.UI/wwwroot/editor/

# Shell (in shell/)
npm ci
npm run host                                 # publish the self-contained host into shell/host/
npm test                                     # type check and unit tests (needs npm run host)
npm run build                                # bundle the shell into shell/dist/
xvfb-run -a npm run test:e2e                 # Playwright smoke test (needs build and host)
npm start                                    # open the app (on a desktop, not in the container)

# Package
node packaging/flatpak/generate-sources.mjs  # refresh the Flatpak's offline sources after .NET, editor or shell dependency changes
flatpak-builder --user --install-deps-from=flathub --force-clean --repo=repo build packaging/flatpak/com.thesereyn.Avysen.yml
dotnet publish src/Avysen.Host -c Release -r win-x64 --self-contained -o artifacts/host/win-x64     # and win-arm64
(cd shell && npx electron-builder --config ../packaging/windows/electron-builder.yml --win --x64)   # and --arm64, on Windows
```

flatpak-builder doesn't run in the Dev Container (its sandbox can't mount `/proc` there), and the Windows installers need Windows: CI's Packages workflow builds both. Releases follow [docs/releasing.md](docs/releasing.md).
