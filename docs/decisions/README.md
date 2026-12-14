# Decision records

Short records of decisions that shape Avysen's design. Add one when a change affects the architecture, adds a third-party dependency (.NET or JavaScript), changes the data format or a security rule, or departs from [architecture.md](../architecture.md). Update architecture.md in the same pull request.

- Copy [0000-template.md](0000-template.md) to the next number, with a short kebab-case title.
- Keep records short. State the decision and its consequences, not the history of the discussion.
- A record is never edited to change its decision. A new record supersedes it, and the old one's status is set to "Superseded by NNNN".

| # | Decision | Status |
| --- | --- | --- |
| [0001](0001-desktop-process-model.md) | Electron shell over a .NET host serving Blazor Interactive Server | Accepted |
| [0002](0002-local-data-in-sqlite.md) | Local data in SQLite through EF Core | Accepted |
| [0003](0003-javascript-islands.md) | C# by default; JavaScript only in named islands | Accepted |
| [0004](0004-shared-page-library-and-project-levels.md) | Shared page library; projects with up to two container levels | Accepted |
| [0005](0005-time-storage.md) | How dates, times and zones are stored | Accepted |
| [0006](0006-local-ai-runtime.md) | Local AI through llama-server and Microsoft Agent Framework | Accepted |
| [0007](0007-launch-secret-and-session.md) | How the launch secret reaches the host and becomes a session | Accepted |
| [0008](0008-instants-stored-as-utc-ticks.md) | Instants are stored as UTC ticks | Accepted |
| [0009](0009-typescript-tooling-for-the-shell.md) | TypeScript compiler and Node types for the shell | Accepted |
| [0010](0010-shell-passes-the-data-directory.md) | The shell passes the data directory to the host | Accepted |
| [0011](0011-shell-files-in-the-data-directory.md) | The shell keeps its files in the data directory | Accepted |
| [0012](0012-how-the-flatpak-is-built.md) | How the Flatpak is built | Accepted |
| [0013](0013-data-protection-keys-in-memory.md) | Data protection keys are held in memory | Accepted |
| [0014](0014-feature-stores.md) | Core services reach the database through feature stores | Accepted |
| [0015](0015-quick-capture-window.md) | The quick capture window and its shortcut | Accepted |
| [0016](0016-backups-and-restore.md) | Backups, restore and the messages they add | Accepted |
| [0017](0017-font-and-icons.md) | Atkinson Hyperlegible Next and Lucide icons, copied into the repository | Accepted |
| [0018](0018-base-address-in-the-content-security-policy.md) | The Content Security Policy allows the app's own base address | Accepted |
| [0019](0019-scripts-beside-components.md) | A script for one component sits beside it | Accepted |
| [0020](0020-editor-packages-and-build.md) | The editor's packages, and how the editor is built | Accepted |
| [0021](0021-browser-tests-with-playwright-for-dotnet.md) | Browser tests with Playwright for .NET | Accepted |
| [0022](0022-page-content-format.md) | Page content: its format, checks and saving | Accepted |
| [0023](0023-attachments.md) | Attachments: how files are stored, sent and served | Accepted |
| [0024](0024-backups-without-attachments.md) | Backups without attachments | Accepted |
| [0025](0025-frameless-main-window.md) | A frameless main window with app-drawn controls | Accepted |
| [0026](0026-areas-hold-pages.md) | Areas hold pages | Accepted |
| [0027](0027-virtual-list-draws-its-own-rows.md) | VirtualList decides its own rows | Accepted |
