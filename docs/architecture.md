# Avysen architecture

This is the technical design of the Avysen MVP, including parts not built yet. Product scope and the core workflows are in [product.md](product.md). Decisions that change this design are recorded in [decisions/](decisions/), and this document is updated to match.

## Overview

Avysen is a single-user desktop app for Linux and Windows. It runs as two processes:

- An **Electron shell** (TypeScript) that owns windows, the tray, notifications and other native integration. It has no application logic and never touches the database.
- A **.NET 10 host** (C#) that owns all data, logic and background services. It serves the UI as Blazor in Interactive Server render mode, over a loopback-only Kestrel endpoint, to the Electron window.

All data lives in one SQLite database and an attachments folder in the app's data directory. JavaScript in the UI is limited to the document editor and small, named interop islands.

Closing the window only hides it. The host, its background services and the tray keep running until the user chooses Quit. The main window has no system title bar or frame: the page draws its own minimise, maximise and close buttons and the areas that move the window ([0025](decisions/0025-frameless-main-window.md)).

## Stack

| Concern | Choice |
| --- | --- |
| Language and runtime | C# 14 on .NET 10 LTS (upgrade to .NET 12 LTS after its release) |
| UI | Blazor, Interactive Server render mode, hosted by ASP.NET Core in the .NET host |
| Desktop shell | Electron with TypeScript; packaged with electron-builder |
| Database | SQLite (WAL mode) through EF Core with code-first migrations; FTS5 for search |
| Document editor | Tiptap (MIT core, on ProseMirror), bundled with esbuild |
| Local AI | llama.cpp's llama-server as a child process; Microsoft Agent Framework on Microsoft.Extensions.AI |
| Tests | TUnit on Microsoft.Testing.Platform; bUnit for components; Playwright for end-to-end |
| Logging | Microsoft.Extensions.Logging with a small file provider written for Avysen |
| Packaging | Flatpak (primary), Windows per-user installers for x64 and arm64, AppImage (best effort) |
| Development | VS Code Dev Containers; GitHub Actions CI |
| Licence | Apache 2.0 |

Prefer .NET built-ins over third-party libraries (see [Built-ins](#net-built-ins)). Every new third-party dependency, .NET or JavaScript, needs a decision record.

## Processes and communication

```
Electron shell (TypeScript)                 .NET host (C#)
  splash, windows, tray, notifications  ◄──► ASP.NET Core + Kestrel on 127.0.0.1:<random>
  single instance, global shortcut           Blazor Interactive Server UI
  start on login, external links             application services, EF Core + SQLite
        │                                     hosted background services
        └─ control channel: newline-delimited JSON over the child's stdin/stdout
```

**Control channel.** A small, fixed set of messages, such as ready (with port), show window, notify, open record and quit. Adding a message type is a deliberate change, not a convenience.

- Each message is one line of UTF-8 JSON with a `type` property, such as `{"type":"ready","port":51234}` or `{"type":"quit"}`. Messages are read strictly: unknown properties and duplicate properties make a message invalid.
- The shell turns the channel on by starting the host with `--Avysen:ControlChannel=true`. It is off for `dotnet run` and `dotnet watch`.
- With the channel on, standard output carries only messages. Logging and anything else written to the console go to standard error.
- The host ignores and logs messages of an unknown type and invalid lines, without logging their content. It stops when it receives `quit` or when the shell closes its standard input.
- The message types are defined once on each side: `Avysen.Host/ControlChannel/ControlMessages.cs` in the host and `shell/src/controlChannel.ts` in the shell.
- So far the host sends `ready`; `captureShortcut`, the quick capture shortcut as an Electron accelerator, after ready and whenever it changes ([0015](decisions/0015-quick-capture-window.md)); `notify`, with a `title` and `body` the shell shows as a desktop notification; and `restart`, which makes the shell stop the host and start it again to finish a restore ([0016](decisions/0016-backups-and-restore.md)). The shell sends `quit`, and `backUpNow` from the tray's Back up now.

**Start-up**

1. Electron starts and shows a local splash window (target under 0.5 s).
2. Electron starts the host with a one-time launch secret and the data directory ([0010](decisions/0010-shell-passes-the-data-directory.md)).
3. The host opens the database, takes a backup and runs migrations if any are pending, starts Kestrel on a random loopback port and reports the port on the control channel.
4. Electron loads the app URL with the launch secret. The host exchanges it once for a session cookie and redirects.
5. The splash closes once the first page has rendered.

If the host crashes, or stops or times out before it is ready, Electron shows an error window with Restart and Open logs, and keeps the tray icon. Quitting closes the windows, sends `quit` and waits for the host to exit, ending it forcibly after 10 seconds. As it stops, the host waits at most 5 seconds in all for saves that screens have put off for a moment, such as the margin width, and for open connections, so a clean stop always fits inside that.

**Tray and windows.** The tray icon offers Open Avysen, Quick capture, Back up now and Quit; clicking it also opens Avysen. Closing a window hides it, and the first time a one-off notification (a tray balloon on Windows) explains that Avysen is still running in the tray. Launching Avysen again hands over to the running copy, which shows its window. Open Avysen and a second launch show whatever is current: the splash, the app window or the error window. Quit, from the tray, stops the host and then the shell.

**The main window's frame** ([0025](decisions/0025-frameless-main-window.md)). The app window is created with `frame: false`, keeping Electron's `thickFrame`, shadow and rounded-corner defaults and its 640 × 480 minimum; it is never transparent. The error window keeps its frame, and the splash and quick capture windows are frameless as before. The page marks the top of the sidebar and a strip across the top of the content as drag regions (`app-region: drag`, set in CSS classes), which move the window and, on a double-click, maximise or restore it. A drag region ignores pointer events and ignores stacking order, so nothing clickable lies under one: the window buttons sit beside the drag regions, and any dialog, menu or toast that overlaps one is `no-drag`. The window's title still follows the page's title. Minimise, maximise or restore and close go from the page to the shell through the app window's preload, and the shell tells the page when the window is maximised or restored and focused or not; none of this uses the control channel. Close hides to the tray as before. What each platform is expected to give, and what still has to be confirmed on KDE Plasma (Wayland) and Windows, is in the decision record.

**Quick capture** ([0015](decisions/0015-quick-capture-window.md)):

- **The window.** A small window, on top of other windows and outside the taskbar, showing the host's `/capture` page. The shell creates it hidden once the app window has rendered, and only shows and hides it afterwards, so opening it takes no page load.
- **Opening it.** The tray's Quick capture, the global shortcut (Ctrl+Alt+Space unless changed in Settings), the same keys inside the app window, or `avysen --capture`. A first launch with `--capture` leaves the app window in the tray.
- **Using it.** Enter saves the text to the Inbox, then empties the field and hides the window; Escape hides it without saving and empties the field. The window also hides when it loses focus, such as after a click elsewhere, without saving: the text stays for next time, and a save already under way finishes. A second Enter during a save is ignored. The page tells the shell it's interactive through `avysen.captureReady()`, and the window is never shown before that. It hides the window through `avysen.closeCapture()`. These two are all its preload exposes.
- **A busy shortcut.** If the global shortcut can't be registered, the shell says so once in a notification.

**Sleep and resume.** Electron's power events call Blazor's circuit pause before suspend and resume afterwards. Component and service state that must survive uses `[PersistentState]`. The template's `ReconnectModal` is the fallback UI. After resume, the host recalculates timers and delivers missed reminders.

## Repository layout and dependency rules

| Path | Contents | May reference |
| --- | --- | --- |
| `src/Avysen.Core` | Domain records and rules, application services (use cases), task filter model, recurrence rules, time module | nothing |
| `src/Avysen.Data` | EF Core DbContext, migrations, FTS5 search, attachment store, backup and restore, export | Core |
| `src/Avysen.UI` | Razor class library: layout, pages, components, interop wrappers, styles | Core |
| `src/Avysen.Host` | ASP.NET Core composition root, hosted services, control channel, session security, AI runtime supervision | Core, Data, UI |
| `shell/` | Electron main process, preload, splash, tray, packaging configuration (TypeScript) | none |
| `editor/` | Tiptap editor island and other UI interop modules (TypeScript), built with esbuild into Avysen.UI's static web assets | none |
| `tests/` | Core, Data, UI component and end-to-end test projects | as needed |
| `tools/` | Development commands, not shipped: `Avysen.SampleData` fills a data directory with synthetic data | Core, Data |
| `packaging/` | Flatpak manifest and Windows installer settings | none |
| `docs/` | Product scope, architecture, decision records | none |

- Core references nothing else in the solution. UI never references Data. These rules are enforced by project references and an architecture test, not by convention alone.
- Code is organised by feature (Tasks, Projects, Pages, Calendar, Capture, Search, Backup, AI), not by technical layer. A feature is built top to bottom in its own folder in Core, Data and UI.
- Folders and projects are created when they are first needed, not as empty scaffolding.

## JavaScript islands

C# is the default for everything. JavaScript or TypeScript is allowed only in these places:

1. **The Electron shell** (`shell/`).
2. **The document editor island** (`editor/`): Tiptap and the Avysen extensions for it.
3. **Small interop helpers** that the browser requires and Blazor cannot do, such as drag and drop for boards, calendars and dashboards, focus management or clipboard access. They live in `editor/` (or a sibling TypeScript folder), are written in TypeScript and are kept small. One that a single component needs can be plain JavaScript beside it, as `<Component>.razor.js` ([0019](decisions/0019-scripts-beside-components.md)).

Rules:

- No JavaScript UI frameworks, component libraries, grid, calendar or charting libraries. Views are Razor and CSS.
- Islands contain no application logic and never talk to the database or the host's HTTP surface. They call into .NET through Blazor JS interop, and .NET owns every state change.
- All TypeScript is bundled with esbuild into files served by the app. No CDN, no runtime downloads, no inline scripts (the Content Security Policy forbids them). The editor is one bundle, `_content/Avysen.UI/editor/editor.js`, loaded as a module through JS interop, with the licences of the packages in it beside it.
- npm dependencies are pinned in a lockfile, limited to what is used, and each one needs a decision record.

## Domain model

| Record | Purpose | Key rules |
| --- | --- | --- |
| Capture | Raw input waiting to be processed | Text and optional link. States: new, processed, discarded. Records which records processing produced. |
| Area | Ongoing responsibility | Optional parent Area, no cycles. A colour, one of the eight in [DESIGN.md](../DESIGN.md), stored as a fixed number: a new Area gets the one the fewest live Areas have, and it can be changed. Never completes; can be archived. |
| Project | Finite outcome | Optional Area. Status: planned, active, on hold, completed, cancelled. Optional target date. |
| Container | Optional level inside a project, typed Group or Objective | Belongs to one project, optional parent container. At most two container levels, in either order. Name, type, order, optional target date. Progress derived from the tasks beneath it. The type is a label only in the MVP. Stored in its own self-referencing table, separate from tasks. |
| Task (`WorkTask` in code) | A single action | Optional project (directly or in any of its containers), or an Area, or neither. Status: to do, in progress, waiting, done, cancelled. Priority, due date, optional due time, repeat rule. |
| Subtask | Smaller step under a task | A task with a parent task; one level only. A parent cannot be completed while subtasks are open unless the user confirms completing them all. |
| Page (`LibraryPage` in code) | A document or a dashboard | One tree of pages (parent optional, no cycles). Title, which is empty until the user names it and is then shown as Untitled. In any number of Areas, through Area page entries. Optional context: the Project it is about. Kind: document or dashboard. The template the page started from (Note, Reference, Meeting, Journal or Decision; the column is still called `DocumentType`) and width (readable, wide or full), stored as fixed numbers. |
| Area page entry (`AreaPageEntry` in code, table `AreaPages`) | A page added to an Area, or hidden in it ([0026](decisions/0026-areas-hold-pages.md)) | Area, page and kind (Added or Hidden), at most one per page and Area. A page is in an Area when it or a page above it is added there and nothing between is hidden: the nearest entry at or above the page decides. Worked out when read, following parents whatever their state; never stored per page. An Area holds only its own pages, not its sub-areas'. Removed outright, never archived or deleted. |
| Event | Appointment in time | Timed (start, end, time zone) or all-day (dates). Optional repeat rule. Optional links to tasks, projects and pages. |
| Work block | Time set aside for a task | Belongs to one task. Timed only. Moving it never changes the task's due date. |
| Tag | Lightweight label | Many-to-many with tasks, projects and pages. |
| Link | Relationship between two records | Source, target, kind (mention, embed, related). Mostly maintained automatically from page content. |

The domain task type is named `WorkTask` to avoid clashing with `System.Threading.Tasks.Task`, and the page type `LibraryPage` to avoid clashing with the `Page` component every screen is drawn in.

**Ownership and lifecycle**

- Every record has at most one owner (Area, Project, Container, parent Page or parent Task). Links never imply ownership.
- Pages belong to one shared library. An Area holds the pages added to it, and each brings the pages inside it, now and later, except those hidden in that Area; it never owns them. A page's context decides which project lists it and what "this project" means for its embeds. "This area" on a page means the Area the page is opened from, taken from its address, or all of its Areas when it is opened from Pages (`AreaContext` in Core). Completing or archiving a project never archives or deletes its pages.
- Moving a task moves its subtasks, and a subtask always stays in its parent's area. Deleting a task moves its subtasks to the trash with it, and restoring it brings back those that went with it. Moving a container moves everything beneath it; a move that would create more than two container levels is refused. Deleting a container asks whether to move its contents up a level or delete them. A task moved into a project takes the project's Area.
- Archive is a reversible visibility flag, separate from status. Delete moves to trash; trash empties after 30 days or on request.
- Archiving or deleting an Area does the same to its sub-areas, in one transaction. A toast then offers Undo, which brings back exactly the areas that changed with it, in one transaction; sub-areas that were already archived or deleted stay so. Sibling Areas sort by name in natural order.
- Tasks in an archived or deleted Area are hidden from every view built on the task filter, but the tasks themselves aren't changed: the filter checks the area's state when it queries. Restoring the area brings its tasks back exactly as they were. A task opened by its link names its archived or deleted area.
- Archiving or deleting a page does the same to the pages beneath it, in one transaction, with the same Undo as for Areas. A move that would put a page inside itself or a page beneath it is refused. A page made or moved inside another is in that page's Areas through it, and one moved out leaves them unless added itself; moving writes nothing to the Area's entries. Sibling pages sort by title in natural order, an untitled page as Untitled.
- Archiving or deleting an Area never changes its pages or its entries. The pages stay in the page tree, and leave the Area's lists until it is restored. Archiving or deleting a page leaves its entries too, so Undo brings it back into its Areas.
- Removing an embed or a link never deletes the target record.

**Common fields on every record:** ID (UUID v7, generated locally), created and updated times, revision number, archived flag, deleted time.

## Data and persistence

- SQLite in WAL mode through EF Core. Raw parameterised SQL only for FTS5 and measured hot paths. The database is `avysen.db` in the data directory.
- Instants (`DateTimeOffset`) are stored as UTC ticks in `INTEGER` columns so SQLite can sort and compare them ([0008](decisions/0008-instants-stored-as-utc-ticks.md)).
- A new DbContext per operation through `IDbContextFactory`. Never hold a DbContext for the life of a Blazor circuit or component.
- Core services reach the database through one store interface per feature, defined in Core and implemented in Data. Store methods are shaped by use cases and each one is a single operation ([0014](decisions/0014-feature-stores.md)).
- Saving sets every record's common fields: a UUID v7 ID from the `TimeProvider` when it is added, the created and updated times, and the next revision. A stale revision raises `RecordConflictException`.
- Every write is one short transaction. A command that touches several records (for example processing a capture into a task and a page) is a single transaction, and an injected failure part-way leaves nothing half-written.
- Optimistic concurrency on the revision number. A conflicting edit shows a clear conflict; it never silently overwrites.
- Every connection runs with `PRAGMA trusted_schema=OFF`, so triggers and views in the database file can't call functions that have side effects. EF Core's connections get it from an interceptor that `AvysenDbContext` adds; the backup and restore checks set it when they open a file.
- Soft delete and archive use EF Core named query filters, switched off one at a time for the Trash and Archive views with `IncludingDeleted()` and `IncludingArchived()`.
- Value objects such as repeat rules, reminder offsets, dashboard layouts and widget settings are EF Core complex types mapped to JSON columns.
- Migrations run at start-up after an automatic backup. A failed migration restores the database from that backup and reports the error; if the backup itself fails, the database is left as it was and not migrated. The app never wipes data to recover.
- Every release must upgrade a database from every earlier released version, tested in CI: a database made by each release is committed in `tests/Avysen.Data.Tests/UpgradeFixtures` and the upgrade tests migrate each one and compare every row.

**Page content** ([0022](decisions/0022-page-content-format.md)) is one JSON document per page in the editor's tree format, stored in `PageContents` under the page's ID with a schema version and a revision of its own. A document any release saved opens in every later one: additions to the schema leave older documents valid, and any other change converts them as they are read. Node and mark types are Avysen's own, defined in `DocumentSchema` in C# and mirrored by the island's extensions; both must equal `editor/schema.json`, which a test on each side checks. The editor isn't trusted, so the host checks every document whole before saving it, and again when opening it. It reads strictly (`JsonSerializerOptions.Strict`, duplicate properties rejected), allows only the schema's nodes, marks, attributes and content, at most 2 MiB and 40 nodes deep, and web links only to http or https addresses. Tables must be rectangular, every row with the same number of cells and none spanning more than one; the island makes pasted tables so, as ProseMirror's table plugin fills and splits cells as it loads them. A document that breaks a rule is refused, never repaired. So that this doesn't stop a page saving, the island brings every change within the same limits as it is made, whatever made it (`editor/src/limits.ts`): a link whose address isn't allowed becomes text, a list or code block goes back to its default, and nesting beyond 40 levels is flattened. `editor/schema.json` states the limits for both sides. In the same transaction as the save, the host replaces the page's Mention and Embed rows in `Links` with those its content makes. Attachment references join with attachments, and plain text for search with the search index. `DocumentEditor` saves a second after typing stops (timed with `TimeProvider`), on blur and before it goes, and reads the document as a JS stream so its size isn't bound by SignalR's message limit. The page shows Saving…, Saved or Not saved. A save that meets newer content is shown and stops saving until the user reloads, so it never overwrites; the typed text stays in the editor to copy. A save the host refuses for breaking a rule is tried again at the next change, so undoing what was refused saves the page. Logs name the rule a document broke, never its content.

**Web links** open outside the app, by Ctrl+click or by Alt+Enter with the cursor in one (`editor/src/webLink.ts`); a plain click edits the text. The island asks for a new window, which the shell refuses, handing an http or https address to the system's browser instead.

**Internal links** point to pages and Areas, never to tasks: a page shows a task by embedding it. Projects join in Slice 4. A link is a `recordLink` node holding only its target's kind and ID, so the document never stores a title. When a page opens, `PageService.DescribeLinkTargetsAsync` gives the editor each target's current title and whether it is archived, deleted or missing, so renames carry through and a link to a target that's gone says so. Typing `[[` or `@` opens one picker; the island asks .NET through the editor's `DotNetObjectReference` (`FindLinkTargetsFor`), and `PageService.FindLinkTargetsAsync` matches live pages and Areas by title. Each save records the links in `Links` as Mention rows. Removing a link removes its row and never changes the target. A page's footer lists the live pages whose content links to it (`GetBacklinksAsync`, from the `Links` index on target).

**Attachments** ([0023](decisions/0023-attachments.md)) are images and files pasted, dropped or chosen (the slash menu's Image or file) into a page. Each is at most 100 MB (`AttachmentService.MaxSize`): the island refuses a larger file before sending any of it, and the host checks the size and the bytes again. The island sends the file to .NET as a stream through the editor's `DotNetObjectReference`, not in one message. `AttachmentStore` writes it to `attachments/incoming/` while hashing it, moves it to `attachments/{sha256}` and reads it back to check it, then records an `Attachment` with its name, type and size. Duplicates are stored once, with a record for each name. Only then does the island insert an `image` or `attachment` node holding the attachment's ID, so a page never refers to a file that isn't there. Saves record each as an Embed row in `Links`. `GET /attachments/{id}` serves the bytes, behind the session cookie like every request, with `nosniff`: PNG, JPEG, GIF and WebP (recognised by their bytes, not their claimed type) as themselves, to show in the page, and every other file, SVG included, as `application/octet-stream` with `Content-Disposition: attachment` and its name. On start and every hour, housekeeping removes what no page uses: attachment records that no row in `Links` targets, counting pages in the trash, and files that no remaining record has, including leftovers in `incoming/`. Nothing less than 24 hours old is removed, by its record's creation time and its file's last write, which an upload of the same bytes renews, so an upload whose page hasn't saved yet, or an image brought back by undo in a page left open, keeps its file. Only files named by a SHA-256 are touched. Removals are logged as counts.

**Search** is an FTS5 index over titles, page text, task notes and capture text. It is derived data and can be rebuilt at any time.

**Captures** keep their text exactly as typed, with an optional http or https link, in `Captures`. Processing one into a task is a single `SaveChanges`: the task, its first activity entry, the capture's new state (processed) and a `CaptureOutputs` row linking the capture to the task are written together or not at all, which a test checks by failing the last insert. Processing one into a page is the same: the page, its content, the entry adding it to the chosen Area, the capture's new state and the `CaptureOutputs` row are one `SaveChanges`, also checked by failing the last insert. The page is a Note titled from the capture's first line, with each later line that has text as a paragraph and the link, if any, as a last paragraph linking to it. A `CaptureOutputs` row names the produced record's type (`Task` or `Page`) and ID without a foreign key, so events can be produced the same way later. Processed and discarded captures are kept, so a task's or page's screen can show the capture it came from as its origin.

**Activity log** records task and project status changes, due date changes and moves, with timestamps, and marks AI-originated changes. There is no sync journal or event sourcing. Task entries live in `TaskActivity`, written in the same transaction as the change they describe, with the old and new values as invariant text (a status name, an ISO date with an optional UTC instant, or an area ID).

**Settings** live in the database, one row per setting with a JSON value, read and written through `SettingsService` with typed `SettingKey<T>` names; a value that can't be read falls back to its default. Anything needed before the database opens, such as the data path and log level, goes in a small `appsettings.json`. Electron keeps its own state, such as whether the tray notice has been shown, in `shell/state.json` in the data directory ([0011](decisions/0011-shell-files-in-the-data-directory.md)).

**Data directories**

| Platform | Data directory |
| --- | --- |
| Linux (Flatpak) | `~/.var/app/com.thesereyn.Avysen/data/avysen` |
| Linux (AppImage) | `$XDG_DATA_HOME/avysen` |
| Windows | `%LOCALAPPDATA%\Avysen` |

Inside the Flatpak, `$XDG_DATA_HOME` already points at the app's own data folder, so one rule covers both Linux rows. Without `XDG_DATA_HOME` the host uses `~/.local/share/avysen`. When the host runs on its own, `Avysen:DataDirectory` in `appsettings.json` overrides the platform default. When Electron starts it, the shell resolves the folder with the same rules and passes it in `Avysen__DataDirectory`, which also overrides it for both processes ([0010](decisions/0010-shell-passes-the-data-directory.md)). Backups go in `backups/` inside the data directory, and exports made without the shell in `exports/`; and a restore is staged in `restore/` until the host restarts. Log files go in `logs/` inside the data directory. Electron's own files, its browser profile and the shell's state, go in `shell/`, and the single-instance lock is held on that folder, so one copy of Avysen runs per data directory ([0011](decisions/0011-shell-files-in-the-data-directory.md)).

## Time

- Instants are stored in UTC and shown in the user's current time zone.
- A timed event stores start and end as UTC instants plus the IANA time zone it was booked in. A 13:00 BST meeting is stored as 12:00 UTC with `Europe/London`.
- Repeat rules keep their local time and zone, so a weekly 13:00 London meeting stays at 13:00 across daylight saving changes. Each occurrence is computed to UTC.
- A task's optional due time is a UTC instant. All-day events and date-only due dates are plain dates with no zone, so "due Friday" stays Friday anywhere.
- Types: `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeZoneInfo` with IANA IDs, and `TimeProvider` (with `FakeTimeProvider` in tests). No date library.
- One time module in Core owns daylight saving rules: a local time in a skipped hour moves forward; an ambiguous one takes the earlier offset.
- No logic reads the system clock directly. Time always comes from the injected `TimeProvider`.
- The time module is `Avysen.Core/Time`: `TimeZoneRules` converts between local times and instants, and `UserClock` gives the current time, today, this ISO week and overdue in the user's zone. The user's zone is the `TimeProvider`'s local zone, which is the system's zone in the app.
- "Today", "this week" and "overdue" are calendar boundaries in the user's zone, recalculated at midnight and on resume.

## Recurrence and reminders

**Repeat rule:** daily, weekly (chosen weekdays) or monthly (day of month), every N periods, with an optional end date or count. A day that doesn't exist in a month (the 31st) moves to the last day of that month.

**Repeating events:** occurrences are calculated when displayed, not stored. Editing one occurrence stores an override; deleting one stores a skip; "this and future" ends the series and starts a new one.

**Repeating tasks:** completing the current task creates the next one, with the next scheduled date calculated from the previous due date, not the completion date. Only one open occurrence exists at a time.

**Reminders:** tasks and events can have reminders at the time or a set offset before. The host's reminder scheduler fires them while the app runs, including with the window closed; Electron shows a native notification and clicking it opens the record. Notification actions: Open, Snooze 10 minutes, Mark done (tasks). A delivery log prevents duplicates. Reminders missed while the app was not running are shown together at the next start, never dropped. Settings state plainly that reminders need the app running and offer Start on login.

## Document editor and live embeds

| Concern | Owner |
| --- | --- |
| Text editing, selection, IME, paste, text undo | Tiptap |
| Slash menu and Markdown shortcuts | Tiptap extensions written for Avysen |
| Document schema, validation, saving | Defined in C#; the TypeScript schema mirrors it |
| Live embeds (task list, single task) | Blazor components mounted into slots the editor reserves |
| Creating, completing or editing tasks from a page | C# application services, the same as everywhere else |

- The document stores only an embed node with its settings, such as `taskQuery { area: "this", subAreas: true, status: "open", due: "any", priority: "any" }` or `taskRef { taskId }`. It never stores copies of tasks. A `taskQuery`'s settings are words, checked by `DocumentSchema` against `TaskListEmbed`'s lists, and `TaskListEmbed.ToFilter` turns them into the one task filter; `area` is `this` (the page's Area context when shown: the Area the page is opened from, or all of its Areas from Pages and in an export; the island is told them as `embedContext.pageAreaIds` and passes them to the component), `any`, or an Area's ID. "This project" joins in Slice 4.
- Tiptap renders a placeholder element for the node, and Blazor mounts a registered component into it using JavaScript root components. The embedded task list is the same Razor component used on dashboards.
- Removing an embed removes only the node. "Create task here" creates a real task and inserts a reference in one step: the island calls `CreateTaskHere` on the editor's `DotNetObjectReference`, the page shows the New task dialog for a title, `TaskService` makes the task in the Area the page is opened from, or, from Pages, in the one chosen in the dialog among the page's Areas (the first by name to begin with), and the island inserts a `taskRef` for the ID it gets back, or nothing if the dialog is cancelled. The save records the embed in `Links` with kind Embed.
- Text undo does not undo task changes. Ticking a task inside a page is a normal task command.
- Pasted HTML is converted into the editor schema, which drops scripts and unknown markup.

**How embeds work** (proven in #140; `tests/Avysen.EndToEnd.Tests` covers each point):

- **Mounting.** Each embed component is registered with `RegisterForJavaScript<T>(identifier)` on the circuit's root components. `DocumentEditor` passes the island the identifier for each embed node. The island's node view makes a frame, `div.embed` with `contenteditable=false`, holding `div.embed-content`. It calls `Blazor.rootComponents.add(content, identifier, parameters)` and keeps what it returns. The parameters are the node's settings as JSON, such as `{ taskId }`. Embed components share the circuit's scoped services with the page, so `TaskChanges` reaches them like any other task list.
- **Updating.** A change to the node's settings calls `setParameters` on the same component. A component changes its own settings, as the task list's Settings do, by calling the island's `updateEmbed(key, attrs)` with the key its node view gave it as `embedKey`; that is a document edit, so it saves with the page and undoes like text. Parameters that come from the page rather than the document, such as its Area for `this`, are the editor's embed context: `DocumentEditor` passes it at mount and through `setEmbedContext` when it changes, and every embed is given it anew. ProseMirror ignores whatever the component renders (`ignoreMutation`) and leaves events inside it to it (`stopEvent`).
- **Lifecycle.** Deleting, undo, redo, cut, paste and moving all make a new node view, and the old one's component is disposed. So a component holds nothing that must outlive its node; it reads what it shows from services. Destroying the editor disposes every embed in it.
- **Keyboard.** The arrow keys select an embed as a whole, like any atom. Enter on a selected embed moves focus to the first control in it, Tab moves on through the component, and Escape returns focus to the text with the embed selected.
- **Dragging.** Only the frame starts a drag. Pressing on it selects the embed alone, and a drag that starts inside the component is cancelled. With a wider selection around the embed, Chromium would drag that selection, serialised with inline styles, which the Content Security Policy reports. Cut and paste move an embed by keyboard.
- **Content Security Policy.** The editor and every extension the slice uses run under the current policy with no violations, tables included. What to avoid, and the way round each:
  - Tiptap's injected style element: the editor is created with `injectCSS: false`, and its styles are in Avysen.UI's CSS.
  - Column resizing in tables, which writes widths into `style` attributes when a table is copied: tables are created with `resizable: false`.
  - Inline styles from a native drag of a selection: drags start only from an embed's frame, as above.
  - Cell alignment, which Tiptap writes as a `text-align` style attribute: cells render it as `data-align`, drawn by the app's CSS.
  - Style attributes and `base` elements in pasted or dropped markup, which ProseMirror would report as it reads them: the island reads such markup first with `DOMParser`, whose documents load, run and report nothing, after taking out any `base` tag.
  - The table's minimum widths, the drop cursor and Tiptap's hidden spans are set through the CSSOM, which the policy allows. Copying serialises in a detached document, so it reports nothing.
- **Undo.** Edits less than half a second apart are one step to undo, which is ProseMirror's default. Text undo never undoes a task change, since tasks change only through services.
- **Typing.** Typing, selection across an embed and IME composition beside one work as in plain text.

**Pasting** is cleaned before the editor reads it (`editor/src/paste.ts`). Script, style, frame, object, form and other active or embedded elements go with their text; event and style attributes go; a link keeps its address only if it is http or https. Bold, italic, strike and cell alignment written as styles, as Google Docs and word processors copy them, become the matching elements. An image written into the markup as PNG, JPEG, GIF or WebP data is stored as an attachment, after the rest of the paste; any other image is dropped, and a remote address is never fetched. When the clipboard holds a file and markup with text, as word processors and spreadsheets copy a picture of what was copied beside it, the text is pasted. The host still checks every document whole, so nothing the island lets through is saved unless the schema allows it.

**Editor features:** paragraphs, three heading levels, bold, italic, strike, inline code, links; bulleted, numbered and checklist lists (a checklist item is page content, not a task); quote, code block, callout, divider; simple tables without merged cells, changed from the slash menu or by Alt+Shift keys; images and attachments by paste, drag or picker; internal links with `[[` or `@`; backlinks in the page's Linked from section; slash commands for every block and embed; Markdown shortcuts; page width (readable, wide, full).

**Built-in templates:** Note (blank), Reference, Meeting, Journal and Decision. `DocumentTemplates` in Core holds each template's name, a line saying what it is for, and its content. A page records the template it started from in its stored `DocumentType` number, which is never shown or changed afterwards: the page doesn't show a type, and there is no way to change it. A new page is made at once with no title and no content, and while it has no content the page offers the templates beneath its title. `PageService.StartFromTemplateAsync` fills an empty page with a template's content and records the template in one transaction, and refuses a page that has content; `CreateAsync` can also make a page from a template. Typing in the page ends the offer. Choosing Note only dismisses it. A page with no title is stored with an empty title and shown as Untitled (`LibraryPage.DisplayTitle`), in the tree, breadcrumbs, window title, links, move targets, toasts and export, where it is named `Untitled.md`; processing a capture still requires a title.

## Views, filters and dashboards

All lists, boards, embeds and dashboard widgets use one typed task filter written in C#, not a general query engine.

- Fields: status, priority, due date (overdue, today, next 7 days, no date, a range), project, container (including those beneath it), area (with "include sub-areas"), tag, has open subtasks, archived.
- Conditions combine with AND. Several values within one field mean any of them.
- Sort by due date, priority, manual order, created or updated. Group by status, project, container, priority or due bucket.
- "This project" and "this area" resolve from the page's or dashboard's context.
- The filter is a C# record translated to an EF Core query, with tests that check exact results. Saved filters can be named and reused.
- Due conditions use the user's today: overdue is before today, next 7 days is tomorrow to seven days from today, and a range includes both ends with either end open. Tasks without a due date sort last, and on one day date-only tasks come before timed ones.
- `TaskFilter` lives in `Avysen.Core/Tasks`. `TaskService` resolves today and sub-areas into a `TaskQuery`, the task store translates that into one query, and grouping runs on the sorted results.
- Manual order uses each task's position. A new task's position is its creation time in UTC ticks, so it goes last.

**App frame:** the app opens on Today. The layout holds the sidebar, the toast area and the app-wide keyboard shortcuts. The sidebar holds New task, the main navigation and the area tree, and stays in place while the page scrolls; in a narrow window it becomes a rail of icons, through CSS alone. Its frame element is focusable, so keys pressed anywhere in the app reach one Blazor handler without a JavaScript helper. Every shortcut is listed in `KeyboardShortcuts`, which Ctrl+/ shows. Unfinished areas of the app have no navigation entry. Undoable actions show one toast at a time with an Undo button (`ToastService`, per circuit), dismissed after 8 seconds.

**Built-in views:** Inbox, Today, Upcoming, Overdue, Waiting, All tasks; each project's list, board and outline; each area's overview; Archive; Trash.

- Inbox holds unprocessed captures only, not tasks. Each one can be processed into a task, with a title suggested from its first line, an area and a due date, or into a page, with a title and an area, or discarded with undo. Captures can also be added there by typing. Today, Upcoming, Overdue, Waiting and All tasks are task filters defined in `TaskViews` and shown by one `TaskView` component:
  - **Today:** open tasks that are overdue or due today.
  - **Upcoming:** open tasks due after today, grouped by due bucket.
  - **Overdue:** open tasks due before today.
  - **Waiting:** tasks with the Waiting status.
  - **All tasks:** top-level tasks, grouped by status.
- Lists render through `VirtualList`, so long lists draw only the rows in view. It doesn't use Blazor's `Virtualize`, whose spacers carry style attributes that the Content Security Policy blocks and reports ([0027](decisions/0027-virtual-list-draws-its-own-rows.md)). The component draws a window of rows between two empty spacers; a small script sets the spacers' heights, asks for another window as the user scrolls, and keeps the rows in view still as the gaps change. Rows need to be much the same height.
- `DayChanges` (per circuit) fires at the next local midnight from `UserClock.NextMidnight` and re-arms itself, so open views move to the new day without a reload.
- Each row has quick actions: complete, reschedule (today, tomorrow, next Monday, no date or a picked date; a timed task keeps its time of day) and snooze (from the later of the due date and today). Each returns a `TaskUndo` holding the previous status and due values, which the toast's Undo button restores through `TaskService.UndoAsync`.

**Context home pages:** each Area and Project opens to a generated overview (open tasks, upcoming dates, pages, recent activity). The user can set one of their own pages as the home instead, and switch back.

**Dashboards:** a page kind with a 12-column CSS grid. Widgets snap to size presets (small, medium, large, full width). Edit mode adds, removes, reorders (drag or keyboard) and resizes; normal mode is fully interactive. Widgets: task list, task board, agenda, project list, page list, counts and progress, text block. On narrow windows, widgets stack in reading order.

**Calendar views** are Razor and CSS: day, week and agenda, month if time allows. Dragging a task onto the week view creates a work block; blocks and events can be moved and resized by dragging.

## Background services

| Service | Runs | Does |
| --- | --- | --- |
| Reminder scheduler | Continuously; wakes at the next due reminder | Fires notifications, records delivery, recalculates after edits and on resume |
| Backup scheduler | Daily at a chosen time, and on start if overdue; looks again at least every 15 minutes | Creates a backup and applies retention; notifies if it fails |
| Day rollover | At midnight and on resume | Refreshes Today, Overdue and repeating items |
| Housekeeping | On start, then hourly | Removes orphaned attachments (`AttachmentCleanup`); will also empty old trash and optimise the search index. Logs counts only |
| Pending saves | On stop | Waits for saves that screens have put off for a moment, such as the margin width, before the host stops (`PendingSavesService`, `PendingSaves`) |
| AI runtime | On demand | Starts, supervises and idles out llama-server |

All are `IHostedService` or `BackgroundService` implementations in the host, with time from `TimeProvider`.

## AI

- The AI layer uses Microsoft Agent Framework on Microsoft.Extensions.AI's `IChatClient`. llama-server is reached through its OpenAI-compatible Chat Completions endpoint. Other providers are added later through the same abstractions.
- The host starts llama-server as a supervised child process, on loopback with a random key, when an AI feature is first used, and unloads the model after a period of idleness.
- Bundled llama.cpp builds: CPU and Vulkan for x64, CPU for Windows arm64.
- Models are small GGUF files, downloaded in the app or imported from a file, never bundled. The download screen shows the model's licence, which the user accepts. One default model is recommended and tested against the capture prompts.
- AI never writes data. It returns typed proposals (create task, set project, add tag, link pages and so on), constrained by a JSON schema. Accepted proposals run through the same application services as manual actions and are marked in the activity log. The last accepted batch can be undone in one step.
- Application commands are exposed to the AI layer as function tools that require approval, so later chat and agent features reuse the same commands, approvals and activity log.
- Context comes from full-text search and the record's own fields. Background AI work runs only when the app is idle.
- Agent Framework packages may still be prerelease: pin exact versions.

## Backup, restore and export

**Backup** ([0016](decisions/0016-backups-and-restore.md), [0024](decisions/0024-backups-without-attachments.md)):

- **The archive.** One zip per backup, named `avysen-backup-<UTC time>-<kind>.zip`, with `avysen.db`, `manifest.json` and `attachments/<sha256>` for each attachment the database records.
  - The database is a consistent copy made with SQLite's online backup API, which includes anything still in the write-ahead log. It must pass `PRAGMA integrity_check` before it is packed.
  - The manifest records the format version, kind, time, app version, schema version (the last applied migration), a record count per table, and the size and SHA-256 of every file in the archive, attachments included, and whether attachments were left out by choice.
  - Attachments are read from `attachments/` as they are: each is named by its bytes and never changes. One missing, or whose bytes no longer match its name, is left out, and the backup goes on and reports how many were, in Settings or in a notification. Files already compressed, known by their first bytes (JPEG, PNG, GIF, WebP, PDF, zip and the office formats, gzip, 7z, MP4), are stored as they are; everything else, the database included, is compressed.
- **Without attachments.** Settings can leave attachments out of daily, manual and before-upgrade backups. The manifest and the file name (`…-daily-without-attachments.zip`) both say so. The backup taken before a restore always includes them, as it is the only way to undo the restore.
- **Checked before it counts.** An archive is written as `.partial`, read back and checked against its manifest, then renamed. Reading an archive trusts nothing in it: only plain relative file names, sizes enforced while reading, and no file missing from either the archive or the manifest.
- **Kinds and retention.** `daily`, `manual`, `before-migration` and `before-restore`. Only daily backups are pruned, keeping the newest 10 by default (1 to 100, in Settings). Pruning happens only when a new daily backup has been checked.
- **When.**
  - Daily at a chosen local time, 12:00 by default, due at the first occurrence of that time after the newest daily backup, so one missed while Avysen was closed runs when it starts.
  - Before every migration and every restore.
  - From Back up now in Settings and the tray. The tray's goes over the control channel, and the host answers with a notification.
- **Where.** `backups/` in the data directory, plus an optional second folder chosen with the system's folder chooser through the app window's preload. Each backup is copied there and checked again, and the same pruning applies there. A failed copy, or an old backup that can't be removed, such as one a sync client holds open, is reported in Settings or in a notification, but doesn't fail the backup. The daily backup's scheduler survives any failure: it logs it, notifies once and tries again an hour later.
- **Code.**
  - `BackupService` in Core holds the settings, the schedule and the pruning.
  - `BackupStore` in Data writes, copies and lists archives, and `BackupArchive` reads and checks them.
  - `BackupScheduler` in the host waits for the next daily backup, looking again at least every 15 minutes and whenever the settings change. After a failure it notifies once and tries again hourly.

**Restore** ([0016](decisions/0016-backups-and-restore.md), [0024](decisions/0024-backups-without-attachments.md)), from a backup in Settings' list or any archive chosen with the system's file chooser:

1. **Check.** The archive's manifest and checksums are checked before anything changes, and an archive from a schema this version doesn't know is refused. Settings then shows what the backup holds, saying so if it was taken without attachments, and asks to confirm.
2. **Back up.** The current data is backed up (`before-restore`).
3. **Stage.** `RestoreStore` unpacks the database and its attachments into `restore/` in the data directory, refusing a backup that holds anything but `avysen.db` and files under `attachments/` named by their SHA-256, and checks it again: every file's checksum, and for the database checksums, `PRAGMA integrity_check`, the schema version, the schema itself, `PRAGMA foreign_key_check`, and the record count of every table against the manifest. A `ready` marker is written last.
   - **The schema.** A backup can be any file the user chooses, so a crafted one could carry triggers or views, or altered tables, under a valid migration ID. A database with any trigger or view is refused, as Avysen's has none. Its tables must be those its migration makes, each with the same columns by name, type, nullability and primary key, and none generated. `ExpectedSchema` learns what they are by migrating an empty in-memory database to that migration, and keeps it for the life of the host. What SQLite reports is compared, not SQL text, so how the SQL is written doesn't matter and can change with EF Core. SQLite's own tables (`sqlite_*`, such as `sqlite_stat1` from `PRAGMA optimize`) are left out. Indexes, check constraints and foreign key declarations aren't compared: none can run code or bring in data.
4. **Restart.** `RestoreService` asks the shell to restart the host through `AppRestart`, which the control channel connects. Without the shell, Settings says to restart Avysen.
5. **Swap.** As the host starts, before the database is opened, `PendingRestore` deletes the old write-ahead log files, so SQLite can't apply them to the restored database. It moves the current `attachments/` into the staging folder and the staged one into its place, then moves the staged database into place, and removes the staging folder. Each step is a rename on one disk, and a swap stopped part-way is finished at the next start. A backup from before attachments brings an empty folder, so the restored data has none, as it had none then. One taken without attachments stages no folder, so the current one stays as it is; housekeeping then removes files that the restored data has no record of. Migrations then run as usual. A staging folder without its marker is removed and ignored.

**Markdown export:** a page, a project (its pages plus a task list) or the whole workspace, to a folder of Markdown files with attachments alongside. Live embeds export as labelled static snapshots. Internal links become relative links. Export is not a backup.

- **A page** exports from its row's menu in the page tree (Export to Markdown…) into a folder chosen with the system's folder chooser, or, without the shell, into `exports/` in the data directory, and a toast says where. The page is saved first, waiting for any save under way, so the file holds what the editor shows. `PageExportService` writes `<title>.md` and puts the attachments it shows in `<title> files/` beside it. Names are made safe on Linux and Windows (`ExportNames`), and nothing is replaced: a name in use, as a file or folder, gets the next number. Attachments are written first and the Markdown last.
- **The Markdown** (`MarkdownWriter`) is GitHub-flavoured and the same for the same sources, which tests compare with expected files. The page title is the only `#` heading, and the document's headings sit a level down, as the app draws them. Tables, checklists and fenced code use GitHub's forms. A callout is a quote labelled Note. A task embed or task list embed is a quote headed with what it showed and the export's date, listing each task with its status, due date and priority. Links to pages and Areas become their titles as plain text, since a page's export holds no other page. Text is escaped so it reads back as itself, never as Markdown or HTML. An image or file whose bytes are missing is named in the text instead.

## Security

**Local host**

- Kestrel listens on 127.0.0.1 only, on a random port. Never on another address.
- A random launch secret is exchanged once for an HttpOnly, SameSite=Strict session cookie. Every request and the Blazor connection require it. The shell passes the secret in an environment variable and the window exchanges it at `/launch` ([0007](decisions/0007-launch-secret-and-session.md)).
- A development-only sign-in, compiled only into Debug builds and answering only in the Development environment, lets `dotnet watch` be used from a normal browser.
- Host and Origin headers must match the loopback address and port. Requests without the cookie, or with a foreign Origin, are refused (tested).
- Antiforgery on form posts. No CORS.
- Data protection keys, which protect antiforgery tokens and Blazor's component state, are held in memory for the life of the host process and never written to disk ([0013](decisions/0013-data-protection-keys-in-memory.md)).

**Electron**

- Renderer sandboxed, context isolation on, Node integration off, no webviews. A minimal preload exposes only the few functions the UI needs. So far the app window's exposes the system's folder and backup file choosers, the folder chooser taking only a purpose (backups or export) that the main process turns into its title, and the window's own controls: `minimizeWindow()`, `toggleMaximizeWindow()`, `closeWindow()` (which hides to the tray), `getWindowState()` and `onWindowState(listener)`, whose state is only `{ maximized, focused }` and never the IPC event or the window's position or size ([0025](decisions/0025-frameless-main-window.md)); the error window's exposes Restart and Open logs, and the quick capture window's exposes only saying it's ready and closing itself. The main process accepts each only from its own window.
- Navigation, redirects and new windows are locked to the app's origin. Only http and https links open in the system browser; anything else is refused. No web permissions are granted.
- The shell's own splash and error pages are local files with their own Content Security Policy.
- Strict Content Security Policy: scripts, styles and the base address only from the app ([0018](decisions/0018-base-address-in-the-content-security-policy.md)).

**Content and data**

- Pasted HTML is sanitised through the editor schema. Attachments are served with a safe content type, as downloads where needed, and never executed.
- Logs contain no document content or personal data by default.
- The database is not encrypted at rest in the MVP.
- The repository contains synthetic data only. No real personal data, secrets or credentials, ever.

## Packaging and platforms

| Target | Package | Notes |
| --- | --- | --- |
| Linux (KDE Plasma, Wayland) | Flatpak, app ID `com.thesereyn.Avysen` | Electron base app runtime; .NET host self-contained in the bundle; native Wayland |
| Other Linux | AppImage | Best effort |
| Windows 10 and 11, x64 | Per-user NSIS installer | Self-contained `win-x64` host, matching Electron and llama.cpp builds |
| Windows 10 and 11, arm64 | Per-user NSIS installer | Self-contained `win-arm64` host, matching Electron and llama.cpp builds |

- The Flatpak manifest is `packaging/flatpak/com.thesereyn.Avysen.yml`, on `org.freedesktop.Platform` 26.08 with the Electron base app, built for x86_64. The build has no network: `packaging/flatpak/generate-sources.mjs` pins the .NET SDK from `global.json`, every NuGet package the host's locked restore uses, the editor's packages, esbuild and Electron in `packaging/flatpak/generated/`, and CI fails if they are out of date ([0012](decisions/0012-how-the-flatpak-is-built.md), [0020](decisions/0020-editor-packages-and-build.md)). The host's module bundles the editor with the Node SDK extension, from the editor's packages placed in `editor/node_modules`. Inside, Electron lives in `/app/avysen` with the shell in `resources/app` and the self-contained host in `resources/host`, started through zypak.
- The Windows app ID is also `com.thesereyn.Avysen`. electron-builder builds one per-user NSIS installer per architecture from `packaging/windows/electron-builder.yml`, with the host published self-contained for that architecture in `resources/host`. The installer needs no administrator rights and installs to `%LOCALAPPDATA%\Programs\avysen`.
- Releases follow [releasing.md](releasing.md): pushing a `vX.Y.Z` tag that matches the version in `Directory.Build.props`, `shell/package.json` and the AppStream metadata builds every package and drafts a GitHub Release with notes from the merged pull requests. The maintainer checks the packages by hand, edits the notes and publishes.
- The Packages workflow builds the Flatpak and both installers for each release. It installs each installer on its own architecture, runs the shell's smoke test against the installed app, and uninstalls it.
- Flatpak permissions: Wayland with X11 fallback, GPU, IPC, the tray (StatusNotifierWatcher), notifications, network (model downloads only), and the background portal for start on login. No home directory access; files come through the file chooser portal.
- `avysen --capture` opens quick capture directly, so a desktop shortcut can be bound to it where a global shortcut is unavailable. On Linux the shell turns on Chromium's `GlobalShortcutsPortal` feature so the global shortcut goes through the desktop portal under Wayland.
- Builds are reproducible: pinned .NET SDK in `global.json`, central package management with NuGet lock files, an npm lockfile, and Flatpak offline sources generated from the lock files.
- Code signing and Windows auto-update come after the MVP. Until the project is public, builds are installed from GitHub Releases or CI artifacts.

## .NET built-ins

Use these before considering a library.

| Need | Built-in |
| --- | --- |
| Survive sleep and resume | Blazor circuit pause and resume, `[PersistentState]` |
| Reconnection UI | The template's `ReconnectModal` (CSP-friendly) |
| Long lists | `VirtualList`, the app's own component, since `Virtualize` can't avoid style attributes |
| Form validation | Blazor validation (`AddValidation`) |
| Components inside the editor | Blazor JavaScript root components; `InvokeConstructorAsync`, `GetValueAsync`, `SetValueAsync` |
| Soft delete and archive | EF Core named query filters |
| Structured values in rows | EF Core complex types mapped to JSON |
| Optional joins | `LeftJoin` |
| Dates, times, zones, test clock | `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeZoneInfo`, `TimeProvider`, `FakeTimeProvider`, `ISOWeek` |
| Natural title sort | `CompareOptions.NumericOrdering` |
| Backup archives and checksums | `System.IO.Compression` async ZIP APIs, `SHA256` |
| Strict JSON | `JsonSerializerOptions.Strict` |
| AI abstractions | Microsoft.Extensions.AI, Microsoft Agent Framework |
| Test runner | `dotnet test` in Microsoft.Testing.Platform mode (set in `global.json`) |
| SQL logging without personal data | EF Core's default redaction of inlined values |

**Third-party dependencies:** Tiptap and the packages it brings ([0020](decisions/0020-editor-packages-and-build.md)), Electron, electron-builder, llama.cpp, Playwright (`playwright-core` for the shell's smoke test), TUnit, bUnit, Playwright for .NET ([0021](decisions/0021-browser-tests-with-playwright-for-dotnet.md)), esbuild, and the TypeScript compiler with Node types for checking the shell ([0009](decisions/0009-typescript-tooling-for-the-shell.md)). The Atkinson Hyperlegible Next font and Lucide icons are copied into the repository ([0017](decisions/0017-font-and-icons.md)). Anything else needs a decision record.

## Engineering conventions

- Nullable reference types on, warnings as errors, file-scoped namespaces, central package versions with lock files.
- C# 14 extension members and the `field` keyword where they simplify code.
- Built-in dependency injection. Plain services with explicit use-case methods. No generic repository, mediator, command bus, CQRS or event sourcing.
- Time from `TimeProvider`; IDs from one UUID v7 generator.
- Logging through `ILogger`, written to rolling daily files with a size cap by the Avysen file provider. Files are named for the local date (`avysen-20261204.log`, then `avysen-20261204-2.log` when one reaches its cap of 10 MB), and the newest 14 are kept. Levels come from `Logging:LogLevel` and the limits from `Logging:File` in `appsettings.json`. Each entry is flushed as it is written, so the files are complete after a crash. Request logging stays at Warning because request lines can carry the launch secret, and EF Core does not log parameter values.

## Testing

| Layer | Tool | Covers |
| --- | --- | --- |
| Domain and services | TUnit | Rules, state changes, recurrence, filters, date boundaries with a fake clock |
| Data | TUnit with a temporary SQLite file per test | Migrations, transactions, concurrency conflicts, search, backup and restore round trips |
| Components | bUnit | Razor component behaviour without a browser |
| End to end, UI | Playwright for .NET against the host in Chromium ([0021](decisions/0021-browser-tests-with-playwright-for-dotnet.md)) | Core workflows, editor embeds, drag and drop, keyboard paths, Content Security Policy violations |
| End to end, shell | Playwright's Electron support | Start-up, tray, close to tray, single instance, notifications, quick capture |
| Release checks | Manual checklist | Flatpak on KDE Wayland, Windows installers, sleep and resume, upgrade from the previous version |

`tests/Avysen.EndToEnd.Tests` starts the host in-process for each test, in the Development environment so it serves static web assets from the build, and signs a Chromium page in through `/launch`. Its own test pages are added through `AvysenHost.Create`'s `configure` hook and `RouteAssemblies`, so they are never reachable in the app. A test waits for `data-interactive` on the app's frame, which the layout sets once the circuit is live, before it acts on a page. Playwright installs Chromium on the first run.

Data tests use real SQLite, never an in-memory substitute. Test data is synthetic. `tools/Avysen.SampleData` fills a data directory with realistic synthetic data, up to the full test dataset, by calling the application services as a user would while moving its clock through six months of history. There is no coverage percentage gate, but critical paths must be tested. These tests are required for the MVP:

- Restore a backup into a clean data directory and compare every record and attachment hash.
- Migrate a database from every released schema version.
- Repeat rules across month ends, leap years and daylight saving changes in at least two time zones.
- A task ticked inside a page shows as done on its board, in Today and on the agenda without a reload.
- An injected failure in the middle of a multi-record command leaves nothing half-written.
- Requests without the session cookie, or with a foreign Origin, are refused.

**CI** (GitHub Actions): build, format check, and unit, data, component and browser tests on every pull request, on Linux x64, Windows x64 and Windows arm64 (or cross-built for arm64 and tested on a device where no runner is available). Packages are built on main and for release tags.

## Development loop

- Day to day, run `Avysen.Host` with `dotnet watch` and open it in a normal browser, using a development-only sign-in. This gives hot reload and browser developer tools.
- Start Electron only when working on the shell, tray, notifications or packaging. Electron needs a desktop session, which the Dev Container does not provide, so it runs on the desktop without .NET. In the Dev Container, `npm run host` in `shell/` publishes a self-contained Debug host into `shell/host/`. Then, on the desktop, `npm ci` and `npm start` in `shell/` build the shell and open the app with that host. `npm test` (in the Dev Container or CI, after `npm run host`) checks types and runs the shell's tests, which start that published host. The shell starts the host in the host's own folder, where it finds `wwwroot` and `appsettings.json`.
- The shell's Playwright smoke test (`npm run test:e2e` in `shell/`, after `npm run build` and `npm run host`) drives the real Electron app with `playwright-core`. It needs a display: in the Dev Container and on Linux CI it runs under `xvfb-run`, which the Dev Container image installs with Electron's system libraries.
- The editor island is built by Avysen.UI's build ([0020](decisions/0020-editor-packages-and-build.md)): `npm ci` in `editor/` when its lock file changes, then esbuild when its sources change, into `wwwroot/editor/` (not committed). So `dotnet build` needs Node, and `dotnet watch` picks up a rebuilt bundle. `npm test` in `editor/` checks types and runs the editor's unit tests with Node's test runner.
- The VS Code Dev Container is the reference environment. The daily loop needs no GUI inside the container.