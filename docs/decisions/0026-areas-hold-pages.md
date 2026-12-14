# 0026: Areas hold pages

- Status: Accepted
- Date: 2026-12-13
- Issue: #196

## Context

Until 0.3.0 a page had one optional Area, a column on the page, and an Area listed the pages that named it. A page couldn't be in two Areas, and the pages inside one didn't come with it: a page made inside another copied its Area once, and moving it changed nothing. An Area should gather everything about it, and a page tree about the house belongs in Home as a whole. Pages still form one shared library ([0004](0004-shared-page-library-and-project-levels.md)), so an Area must never own a page. Tasks keep their one Area.

## Decision

- An Area holds pages through entries in `AreaPages`: an Area, a page and a kind, Added or Hidden. A page has at most one entry in each Area. Entries are records like any other (UUID v7, times, revision), are removed outright when no longer wanted, and are never archived or deleted.
- Which pages an Area holds is worked out, never stored. Each page takes the nearest entry at or above it in that Area: an Added entry puts the page, and every page inside it, in the Area; a Hidden entry leaves it, and every page inside it, out. A Hidden entry counts only where a page above brings the page in, and a page added inside a hidden one is in the Area again. So a page is in an Area when it or a page above it is added there and nothing between is hidden.
- Membership follows each page's parent whatever its state, so archiving, deleting or restoring a page never changes the Areas of the pages inside it. Lists show only live pages; a live page whose parent isn't live shows at the top of the Area's tree.
- A page can be in any number of Areas, and hidden in one while shown in another. An Area holds only its own pages, not its sub-areas'.
- Moving a page writes nothing to `AreaPages`: moved inside an added page it joins that page's Areas, and moved out it leaves them, unless added itself. A Hidden entry stays with its page wherever it goes.
- `PageService` has the use cases: add a page to an Area (a hidden page becomes added), remove it (pages hidden inside it that nothing else brings in are forgotten), hide a page inside one, show it again, list an Area's pages as a tree marking each Added, Included, Hidden or inside a hidden page, and list the Areas a page is in. Only live Areas are listed; entries in an archived or deleted Area stay, so restoring it brings its pages back.
- Processing a capture into a page adds the page to the chosen Area in the same transaction.
- A page opened from an Area carries that Area in its address (`/areas/{areaId}/pages/{pageId}`), and "this area" on it, for task list embeds and Create task here, is that Area, so the same page shows each Area its own tasks. Opened from Pages, or from an Area it isn't in, "this area" is all of the page's Areas: a task list embed lists the tasks of every one, and the New task dialog from Create task here offers them, the first by name chosen. A page in no Area has none. `AreaContext` in Core is the one place that rule lives. The Markdown export has no Area it is opened from, so it uses all of the page's Areas.
- The `AddAreaPages` migration keeps every page in exactly the Area it had, or in none. A page whose parent had the same Area, or none like its parent, needs no entry: it comes through its parent. Any other page is added to its own Area, if it has one, and hidden in its parent's, if that has one, so it doesn't come into its parent's Area. Archived and deleted pages and Areas move the same way. The column is then dropped. As for every migration, a backup is taken first.

## Consequences

- A page's Areas can't be read from the page alone: lists read every page and the Area's entries, which is cheap at the sizes Avysen expects.
- After upgrading, every page is in exactly the Area it had. A page whose Area differed from its parent's is hidden in its parent's Area, and showing it there brings it in as the model now has it.
- Undo of archiving or deleting needs nothing new, because entries are never touched by either.
- Backups and restore cover `AreaPages` like any other table: its foreign keys, columns and row count are checked when a backup is restored.
- The upgrade test no longer expects `Pages.AreaId` to survive; a test of its own checks that every page is in exactly the Areas it had.
