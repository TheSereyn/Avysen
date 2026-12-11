# Avysen: product scope

Avysen is in early development, and much of what follows is not built yet: the [README](../README.md) says what works now. This document defines what the Avysen MVP is, what it is not, and the workflows that decide when it is done. Technical design is in [architecture.md](architecture.md). Work is tracked in GitHub issues and milestones.

## What Avysen is

Avysen is a personal, local-first desktop app for capturing, organising, finding and acting on information. Knowledge, tasks, projects and calendar are equally important and connected, so nothing has to be moved by hand between a notes app, a task app and a calendar.

It runs entirely on the user's machine, with no account or server. Data stays local, with automatic backups and a portable Markdown export.

## Goals

- **One record, many places.** A task appears in its project, on a board, inside a document and on the agenda, and it is the same record everywhere.
- **Capture is fast; organising comes later.**
- **Knowledge, tasks, projects and calendar matter equally.**
- **Documents with live components.** Pages contain live task lists and task references, and can be readable, wide or full width.
- **A sensible, lightweight task and project system**, not an enterprise project management suite.
- **A resident desktop app.** A window appears at once, the app is responsive once loaded, and a tray icon keeps background services running when the window is closed.
- **Local by default.** Fully usable offline, with no account, no server and no telemetry. Data stays on the machine unless the user turns on a connection to a cloud service, which is for after the MVP.
- **Linux first** (KDE Plasma on Wayland, packaged as a Flatpak), with Windows x64 and Windows arm64 also supported.
- **AI that helps organise**, running on a small local model, with every change proposed for the user's approval.

## Non-goals for the MVP

- Sync between devices, mobile apps or multiple users. Each install has its own data.
- Collaboration, sharing or real-time co-editing.
- External calendar sync, plugins or automation.
- General AI chat or autonomous agents. AI is limited to the features in [AI assistance](#ai-assistance).
- A generic database product: no custom record types, formulas or arbitrary query builder.
- Markdown import, or Markdown as the storage format.
- macOS packages (the design must not block them later).

## MVP scope

| Area | In the MVP |
| --- | --- |
| Capture | Quick capture window from the tray, an in-app shortcut and a global shortcut. Inbox. Process a capture into a task, page or event. |
| Organisation | Nested Areas. Projects (in an Area or standalone). Nested pages. Tags. Links and backlinks. Favourites. Archive and trash. |
| Tasks | Title, notes, status, priority, due date, optional due time, tags, one level of subtasks. Inbox, Today, Upcoming, Overdue and Waiting views. Repeating tasks. Reminders. |
| Projects | Project, up to two optional container levels (Group or Objective, in either order), Task, optional Subtask. List, board and outline views. Progress. Target date. Complete and archive. |
| Documents | Block editor with slash commands, headings, lists, checklists, quotes, code, callouts, dividers, simple tables, images and file attachments, internal links. Live embeds: task list and single task. Page width setting. Built-in document types. |
| Dashboards | Generated home pages for each Area and Project. User dashboards on a 12-column grid with a fixed widget set and size presets. |
| Calendar | Timed and all-day events. Work blocks linked to tasks. Day, week and agenda views (month view if time allows). Task due dates and project target dates on the agenda. Repeating events. Reminders. |
| Search and views | Full-text search across everything. Quick switcher (Ctrl+K). Saved task filters over a fixed set of fields. |
| Safety | Automatic daily backup with retention, manual backup and restore, Markdown export of a page, a project or the whole workspace. Activity log for tasks and projects. |
| App | Tray icon, close to tray, background reminders and backups, optional start on login, single instance, light and dark themes, full keyboard navigation. |
| AI assistance | Local model only. Capture that splits several ideas into separate items, inbox triage, maintenance review, link suggestions, summaries. All changes proposed for approval. |

**Scope rule:** anything added to the MVP must replace something of similar size, or move the MVP date.

## Core workflows

These eight workflows define "done" for the MVP. Each one is an end-to-end acceptance test.

1. **Capture and process.** Press the capture shortcut or use the tray menu, type one thought or several, press Enter. The text is saved at once; with AI on, it is split into suggested items to accept or adjust. Later, process a capture into a task, page or event, with project, area and date. The original capture text is kept as the record's origin.
2. **Plan a project.** Create a project in an Area, add groups, objectives and tasks, drag tasks between columns on the board, and see progress update. Completing the project warns about open tasks and never deletes linked pages.
3. **Work today.** Open Today: overdue items, items due today and scheduled work blocks in one list. Complete, reschedule or snooze in a single action. A repeating task creates its next occurrence when completed.
4. **Write a document with live tasks.** Create a page under a project, type with Markdown shortcuts and slash commands, insert a task list embed filtered to this project, and tick a task inside the page. The board and Today reflect it immediately.
5. **Reuse knowledge.** Link one page from two projects. Both show it, there is one record, and its backlinks list both projects.
6. **Plan time.** Drag a task onto the week view to create a work block. Moving the block never changes the due date. Add a repeating event. Receive a reminder notification with the window closed and the app in the tray.
7. **Find anything.** Ctrl+K finds pages, tasks, projects and areas by title. Full search finds text inside pages and notes.
8. **Stay safe.** A backup runs daily without being asked. Restoring a backup into a clean install brings everything back, including attachments, unless the user chose to leave them out of backups. A backup says when it has none, and when one couldn't be backed up. A project exported to Markdown reads correctly in any text editor.

## Keyboard

| Shortcut | Action |
| --- | --- |
| Ctrl+K | Find any record and run commands. In the editor with text selected, insert a link instead. |
| Ctrl+Shift+P | Commands only |
| Ctrl+N | New task |
| Ctrl+/ | List all shortcuts |
| Ctrl+Alt+Space | Global quick capture (configurable) |
| / (in the editor) | Slash menu |

Every action is reachable by keyboard. Global shortcuts avoid Alt+Space and Windows-key combinations.

## Performance targets

Measured on a reference machine with the test dataset. They are targets to measure against, not guarantees.

| Measure | Target |
| --- | --- |
| Launch to splash window | under 0.5 s |
| Cold launch to usable app | under 3 s |
| Show the window from the tray | under 0.3 s |
| Navigate between views and pages | under 100 ms to show content |
| Task action reflected everywhere | under 100 ms |
| Typing in the editor | no perceptible lag |
| Quick capture, shortcut to typing | under 0.5 s |
| Search results while typing | under 150 ms |
| AI capture, Enter to split cards | under 3 s |

Test dataset: 10,000 tasks, 2,000 pages, 5,000 events and 1 GB of attachments, all synthetic.

## UX principles

- Keyboard first.
- Optimistic UI only where it is safe. A failed save is never silent.
- Long lists are virtualised.
- Light and dark themes that follow the system. Accessible labels and visible focus on every control.
- No modal dialogs for routine work. Confirmations only for destructive actions that cannot be undone; everything else gets an undo toast.

## AI assistance

- Capture splits text holding several separate ideas into separate items, each with a suggested type (task, page or event), title, project or area, tags and date or time where the text gives one. Results appear as editable cards: Enter accepts all, and each card can be changed, merged or discarded.
- The raw text is always saved first, so nothing is lost if the model is slow, unavailable or wrong. With AI off, capture saves the text as a single Inbox item.
- Inbox triage, a weekly maintenance review, link suggestions and summaries of a page or completed project.
- AI never changes data directly. It returns proposals that the user accepts, edits or rejects. The last accepted batch can be undone in one step.
- No model ships with the app. Users download a model in the app, or import a GGUF file, and accept that model's licence.
- The app works fully with AI switched off.

## After the MVP

Planned, in rough order, and not part of MVP work:

1. Custom fields, custom document types and templates.
2. Richer views: OR filters, filters over pages and events, shared dashboard filters, free widget resizing, charts.
3. Encrypted backups and backup to a chosen cloud folder.
4. Markdown import.
5. Folder-based sync between a user's own devices.
6. External calendar sync.
7. Hosted model providers, then a chat interface and agentic workflows built on the same commands and approvals.
8. Mobile.