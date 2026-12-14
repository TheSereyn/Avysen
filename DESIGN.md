# Avysen's design

How Avysen looks, and why. Read it before changing anything the user sees. What the app does is in [docs/product.md](docs/product.md), and how it's built is in [docs/architecture.md](docs/architecture.md).

To change the design, change this file and the code in the same pull request. Colours, sizes and spacing in code come from the tokens named here, never from values of their own.

## Principles

1. **Time is the structure.** The margin says when. Use it for a due date, a capture time, a date edited. On screens without time, such as Settings, it holds section headings. On Pages and Areas it holds navigation instead, and the line says where you are in it.
2. **An open ring is something still to do.** The ring comes from the app icon. It is used only for completing things, never as decoration: where you are in a tree is marked with dots, not rings.
3. **Quiet everywhere else.** One accent colour. No gradients, no cards around list items, and shadows only on things that float.
4. **Colour never carries meaning alone.** Overdue, priority, status and area are always also in words.
5. **Keyboard first.** Focus is always visible, and whatever appears on hover also appears on focus.

## Colour

Colours, sizes and spacing are in `src/Avysen.UI/wwwroot/tokens.css`. Colours follow the system theme through `light-dark()`. A test checks that they match the tables here, and their contrast.

| Token | Light | Dark | Use |
| --- | --- | --- | --- |
| `--ground` | `#ffffff` | `#111a17` | Page background |
| `--sidebar` | `#e6f0eb` | `#0c1311` | Sidebar background |
| `--surface` | `#ffffff` | `#18231f` | Fields and buttons |
| `--raised` | `#ffffff` | `#1b2723` | Dialogs and other floating things |
| `--text` | `#11271f` | `#e0ebe6` | Text |
| `--muted` | `#52675e` | `#9bb0a7` | Supporting text, dates, placeholders |
| `--line` | `#d3e0d9` | `#2b3a34` | The margin line and dividers; never the only edge of a control |
| `--control` | `#73897f` | `#6b8479` | Borders of fields and buttons (3:1 or better) |
| `--accent` | `#0b6b4f` | `#63c9a0` | Rings, links, primary buttons, focus |
| `--accent-strong` | `#08523c` | `#8adcbb` | Primary button hover |
| `--accent-soft` | `#dcefe6` | `#1d3a30` | Hover and selected backgrounds |
| `--on-accent` | `#ffffff` | `#08211a` | Text on accent |
| `--danger` | `#b3341b` | `#ff9c86` | Overdue, errors, destructive actions |
| `--warn` | `#8a5a00` | `#eebf5c` | Waiting, warning icons |
| `--warn-soft` | `#fff1cf` | `#3a2f14` | Message background |
| `--toast` / `--on-toast` | `#20242a` / `#ffffff` | `#eceff2` / `#16191d` | Toasts |

Area colours, used for the area marker only:

| Name | Light | Dark |
| --- | --- | --- |
| Red | `#b0402b` | `#f0998a` |
| Amber | `#8f5f00` | `#e3b458` |
| Green | `#3a702f` | `#8fcb80` |
| Teal | `#0b6b7c` | `#6cc5d6` |
| Blue | `#2d5bb8` | `#8fb2f5` |
| Purple | `#7347b0` | `#c3a3f0` |
| Pink | `#a83a78` | `#f09ac6` |
| Grey | `#5b646b` | `#aab4ba` |

## Type

Atkinson Hyperlegible Next for everything, falling back to the system font. Sizes are in rem, so they follow the user's font size.

| Use | Size | Weight | Line height |
| --- | --- | --- | --- |
| Margin date numeral | 3.25rem | 700 | 0.82 |
| Page title | 2.375rem, letter spacing -0.02em | 700 | 1.15 |
| Task title as page heading | 1.875rem | 700 | 1.2 |
| Heading 1 in a document | 1.625rem | 700 | 1.25 |
| Heading 2 in a document | 1.375rem | 700 | 1.25 |
| Section heading; heading 3 in a document | 1.1875rem | 650 | 1.3 |
| Task title in a list | 1.0625rem | 400 | 1.45 |
| Body, controls | 1rem | 400; 550 for buttons | 1.45 |
| Supporting text | 0.875rem | 400 | 1.45 |

Code, inline and in code blocks, is in the system's monospace font (`--font-code`), at 0.9em inline and the supporting size in a block.

Sentence case everywhere; no all-capitals labels. Figures that line up, such as times, are tabular. Prose stays under about 70 characters a line.

## Space and shape

- Spacing steps: 4, 8, 12, 16, 24, 36 and 44 px (in rem).
- Corner radius: 8 px for controls, 12 px for dialogs, messages and toasts. Rings are circles.
- Controls are 38 px high, 30 px for small ones. Task rows are at least 56 px high. Every target is at least 24 × 24 px.
- Icons are 1.15em, outline, 1.9 stroke, in the colour of their text. An icon without a visible label has an accessible name and a tooltip.

## Layout

```
┌───────────┬──────────────┬──────────────────────────────┐
│ ○ Avysen  │            6 │  Today                       │
│ New task  │       Sunday │  5 due, 2 overdue            │
│           │     December │                              │
│ Inbox     │              │                              │
│ Today     │              │                              │
│ Upcoming  │              │  Overdue 2                   │
│ …         │        4 Dec ○  Book the boiler service     │
│ Areas     │              │  ■ Home            ⚑ High    │
│ ■ Home    │              │  Today 5                     │
│   ■ Garden│        14:00 ○  Call about the ladder       │
│           │              │  ■ Home                      │
│ Settings  │              │                              │
└───────────┴──────────────┴──────────────────────────────┘
   232 px       148 px      36 px gap, then at most 760 px
```

- The sidebar is 232 px wide; below 900 px it becomes a 58 px rail of icons, whose labels show beside them on hover and focus. The area tree gives way to one Areas link.
- The Areas link is a row with a quiet + at its end, New area, and the tree of Areas beneath it, each level indented 16 px. Each Area's row has a ⋯ Menu at its end: Settings…, New area inside, Move to…, a divider, Archive and Delete. The + and the ⋯ are invisible at rest but the keyboard still reaches them; they show when the row is hovered or has focus, or its menu is open, and a name stops short of them so it never runs underneath. An Area's markers stay level with the folder icon's centre, and its name with the labels above. Settings… opens a Dialog for the Area's name, colour and the Area it's inside, which New area and New area inside use too, with the colour the fewest Areas have chosen to start; Move to… opens a Dialog with one Select, the top level first, that leaves out the Area and the Areas inside it. Save and Create are the dialog's primary button; Escape or Cancel closes it without a change, with focus back on the ⋯ that opened it. Delete moves the Area and the Areas inside it to the trash at once, without asking, and Archive hides them; each says so in a toast with Undo. When an Area goes, focus moves to the next Area, or else the previous one, or else the Areas link; Save and Move to… return focus to the Area's ⋯ even if the Area has moved in the list.
- An Area dragged onto another in the sidebar moves inside it: the row under the pointer shows the dashed `--accent` outline on `--accent-soft` the page tree uses, and only where the Area could go, not onto itself, the Area it's already in or an Area inside it. Dropped onto the Areas link, which shows the same outline while a nested Area is dragged, it goes to the top level. A move that would make a loop, such as onto an Area inside it, is refused with a toast. Moving by keyboard is Move to….
- In the rail the tree and its buttons are not shown, and the Areas page has every Area as a link with the same ⋯ Menu always in view at its end. Keyboard shortcuts and Settings are not kept in view there, as they are beside the tree: in a window too short for every icon, at 640 × 480 with large text, the rail scrolls, so that nothing is covered and every icon can be reached.
- Pages have one sidebar link, Pages, after All tasks and before Areas. The sidebar never shows the page tree, which can be thousands of pages long: the margin of Pages does.
- The page tree is in the resizable margin of Pages and of every page, as a MarginTree titled Pages, in title order, with the open page marked. It is one tree for all of them, so opening a page from it draws only the page: the tree stays, and so does how far it was scrolled. Above it, in the margin's width, are the heading Pages with a quiet + at its end (New page), and a Find a page search field, which stay in view while the tree scrolls beneath them. A new page is made at once, untitled, inside the page whose row it was asked from or at the top level, and opened with the cursor in its title. Typing in the field narrows the tree to the pages whose titles hold what was typed, ignoring case, and the pages they are inside, all opened up whatever was collapsed; Escape clears it, and when nothing matches the margin says No pages match. In the drawer that Escape only clears it: with the field empty, the next Escape closes the drawer.
- Each page's row has, at its end, a quiet + (New page inside) and a ⋯ Menu, which show as other tree actions do. The menu has New page inside, Move to…, Export to Markdown…, a divider, Archive and Delete. Move to… opens a Dialog with a Find a page field and, beneath it, the pages the page could go inside as buttons, each with the pages it is inside before its title in `--muted`, the top level first. The page, the pages inside it and the page it is already in are not offered. Choosing one moves the page, Enter in the field chooses the first, and Escape or Cancel closes it without a move; focus goes back to the page's row, since the buttons at the end of the row are hidden until it is focused. Delete moves the page and the pages inside it to the trash at once, without asking, and Archive hides them; each says so in a toast with Undo, naming the page and how many pages inside it went with it, such as “Garden” and the 2 pages inside it moved to the trash. Deleting or archiving the open page opens Pages.
- A page dragged onto another in the tree is dropped inside it, and the row under the pointer shows a dashed `--accent` outline on `--accent-soft`, only where the page could go: not onto itself, the page it is already in or a page inside it. While a page inside another is dragged, a dashed line saying "Move to the top level" shows at the foot of the tree, and stays in view at the bottom of the margin when the tree is longer; it comes after the rows so nothing moves under the pointer. A drop onto a page inside the one dragged is refused with a toast saying why. Moving by keyboard is Move to…. Below 900 px the tree, with the same heading, field and actions, is in the drawer.
- With no page open, Pages is a screen of its own beside the tree: the heading Pages, and a Recently edited section of the 20 pages most recently made, renamed, moved or typed in, newest first, each a link with the pages it's inside after it in `--muted`, such as in Garden. With no pages at all it says so and points to the + beside Pages.
- An Area is a screen like Pages: a resizable margin of navigation beside the Area's own screen or a page opened from it, in the same screen so that opening one page from another doesn't draw the margin again. The margin, from the top, has the Area's marker and name as a heading with the Area's ⋯ Menu at its end, the same as the sidebar's; Open tasks, a row with the list-checks icon and the number of open tasks at its end in `--muted`, which is the open item, on `--accent-soft` with its dot on the line, while no page is; then the heading Pages with an eye button and a quiet + at its end, and the Area's pages as a MarginTree that scrolls on its own. With no pages it says No pages yet and points to the +. The pages are those added to the Area and the pages inside them, in title order, each level in; the pages the Area leaves out are not shown. Below 900 px the margin is in the drawer, whose button says the Area's name.
- Open tasks, the Area's screen, has the Area's marker and name as its title, Areas and the Areas it is inside as breadcrumbs, then Open tasks with its count: a quick add and the Area's open tasks, soonest first, as task rows. The margin holds navigation here, so a row's date is not in it: it is at the end of the row, beside the title in the small size, in `--muted` and in `--danger` when overdue, before the buttons that show on hover. The Area's sub-areas follow in a Sub-areas section, as links with their markers, when there are any. Everything else about an Area, its name, colour, parent, archive and delete, is in its ⋯ Menu.
- A page opened from an Area has the Area's address, areas/<Area>/pages/<page>, shows beside the Area's margin with its row marked, and has the Area as the first item of its breadcrumb, then the pages it is inside within the Area. A page the Area doesn't hold says so, with links to open it from Pages or go back to the Area. Archiving or deleting the open page returns to the Area.
- + beside Pages opens Add pages, a Dialog with a Find a page field above the whole page tree, as a MarginTree in a box 18 rem high, or less when the window is too short for that, that scrolls on its own, and a Done button. Pages can be chosen at any level; choosing one adds it to the Area at once and brings the pages inside it, which then show beneath it as Included, in `--muted`, so Home renovation brings Bathroom and Tile options, and Bathroom alone brings only itself and Tile options. A page added to the Area shows a tick and Added at the end of its row, and a page hidden in it is in italics with Hidden here; choosing a page already added changes nothing. Titles line up whether or not a row has a tick. Each choice is said aloud in a status message, such as Added Home renovation, with 2 pages inside it. Typing in the field narrows the tree as it does in Pages, with everything opened up; Escape or Done closes it with focus back on the +.
- A page's ⋯ Menu in an Area has, first, what can be done to it there: Remove from Home for a page that was added, Hide in Home for a page inside one that was, or Show in Home for a hidden page; none for a page inside a hidden one. A divider follows, then the page's own actions as in the page tree: New page inside, which opens the new page from the Area, Move to…, Export to Markdown…, a divider, Archive and Delete. Removing a page takes the pages it brought with it. Hiding a page hides the pages inside it, and the pages stay in Pages and in the Area's other places.
- The eye beside + shows the hidden pages, and is there only while the Area has some. It is an icon button that is faded until pressed, then `--accent` on `--accent-soft`, with `aria-pressed` and a tooltip saying how many pages are hidden. Pressed, the pages hidden in the Area and those inside them join the tree in `--muted` italics with the eye-off icon before the title.
- A page's title is a field that reads as a heading, as a task's is, with the content beneath it. It reaches out to the left of the content but not the right, so that its focus ring has room before the window's edge at 640 px, and a title too long for it ends in an ellipsis until it is edited, never cut off in the middle of a letter. Under the title, in the summary's place and in `--muted` at the small size, is one line: the Areas the page is in, each a link to that Area, then a status that says Saving…, Saved or Not saved, with a middle dot between each. Areas the page is in through a page it is inside are listed too; a page in no Area shows only the status. At the right end of the line is the width button: a quiet small Button with the move-horizontal icon and the page's current width, Readable, Wide or Full width, that changes it to the next each time it is pressed, and back to Readable after Full width. Its accessible name says the width and that it changes it, such as Page width: Wide. Change it. When the line runs out of room it wraps, with the button after the rest. Why a save didn't happen is a Message above the content. A page has no sections for its settings: moving, exporting, archiving and deleting it are in its row's ⋯ Menu in the tree, and which Areas hold it is chosen from the Area, with Add pages and the page's Menu there. Making a page inside another is the + on its row. A page's Linked from section, after its content, lists the pages that link to it, when there are any.
- The margin is 148 px wide, its text aligned right, ending 24 px from the line; below 1000 px it is 100 px. With text so large that even that doesn't fit, what's in the margin moves above the content it belongs to. These widths are in ems in code, so larger text counts as a narrower window. A margin the user has resized is kept as pixels at the default text size and drawn in rem, so that it grows with the text in it: at 200% text the margin is twice as wide, and titles in the tree keep the room they had instead of being cut to a character or two.
- The line is 2 px wide in `--line`, and runs the full height of the page, including beyond the window when it scrolls. Rings are 22 px with a 2.5 px border, centred on the line, filled with `--ground` so the line doesn't show through.
- On Pages and Areas the margin has a second job: it holds navigation, a tree, instead of dates. Such a margin is resizable: the line is its handle, a focusable separator that lights in `--accent` while pointed at, dragged or focused. Dragging moves it, Left and Right move it by 16 px, and a double-click returns it to 270 px; it stays between 200 and 420 px, all at the default text size, and a drag moves it by the same amount of text whatever the size. Each screen keeps its own width, which is remembered after a restart. The margin's content scrolls on its own, below the window's strip, while the line runs the full height of the page. The separator is `no-drag`, so it can be dragged along its whole height, including where the strip crosses it. Task views and every other page keep the fixed margin above.
- The tree in the margin is rows 34 px high. Each has a chevron (rotated to point down when open), an optional icon, the title and, at the end, actions. A level is 16 px further in. A title too long for the margin ends in an ellipsis, with the whole title as its tooltip. A muted or italic title is for an item that is there but out of the way. Actions show while the row is pointed at or has focus, or one of their menus is open, and always on touch. When a row goes, such as after Archive or Delete, focus moves to the next row, or else the previous one, so that it never falls to the page. The open item's row is on `--accent-soft`. Which items are collapsed is remembered for each tree.
- Markers on the line show where you are in the tree. The open item has a 12 px `--accent` dot centred on the line beside its row, and each item it is inside has a 7 px `--control` dot. When the open item is inside a collapsed one, its dot sits beneath the collapsed item's dot on that row, both centred on the line. The dots have a ring of `--ground` round them so that the line doesn't show through. They are never the only sign of where you are: the open row is also highlighted and selected for assistive technology.
- Below 900 px there is no room for a margin beside the content. The tree moves into a drawer, 18 rem at most, on `--ground` with the shadow, over a scrim, both `no-drag` like any overlay on the window. A quiet button with a panel icon and the tree's name, such as Pages, at the top of the content opens it; Escape, the scrim or choosing an item closes it. One Escape does one thing: a field in the drawer that has text to clear, such as Find a page, uses it, and the next one closes the drawer. The open drawer is modal, as a Dialog is: it is a dialog named for its button, and everything outside it is inert, so Tab and Shift+Tab stay in it and screen readers don't reach the page behind. The scrim, toasts and errors stay available. Focus moves into the tree when it opens and back to the button when Escape closes it, or when an item is chosen, since the row that was chosen is shut away with the drawer, unless what was chosen has put focus somewhere itself, such as a new page in its title. Widening the window past 900 px closes it, so it never opens again by itself. The line has no markers then, and the margin beside the content is 12 px. The button sits in the page's padding, below the window's strip.
- Content starts 36 px after the line and is at most 760 px wide. Views that need width, such as a board or a calendar, can use all of it with a 72 px margin. A page's width is Readable (lines of at most 70 characters), Wide (text up to 1200 px, `--content-width-wide`) or Full width; Wide and Full use the wide page's margin.

## Components

Shared components live in `src/Avysen.UI/Components`. A screen is put together from these, and adds styles only to place them. If nothing here fits, add a component or a variant and describe it here, rather than styling one screen. Tests fail when a screen writes its own colour, an inline style or a raw control; the few exceptions are listed with their reasons in `DesignRuleTests`.

### Controls

Every control has rest, hover, focus and disabled states. Focus is always the 2 px outline. Disabled controls are at half strength.

| Component | Use it for | Variants | Don't |
| --- | --- | --- | --- |
| Button | Doing something | **Primary:** the one main action of a form, dialog or page. **Standard:** everything else. **Quiet:** minor actions beside others, such as Discard. **Danger:** deleting or replacing data. Each in normal and small, with an optional icon before its label | Use two primary buttons together, or a button to go to another page: that's a link |
| IconButton | A repeated action in a row, where a label would be noise | One | Use it for a page's main action |
| Field | A label above a control, with an optional hint, and an error that says how to fix it | With a hint, with an error | Use a placeholder as the only label |
| TextInput, TextArea, Select, DateInput, TimeInput, NumberInput | Entering a value | One style | Set widths in pixels: use a grid, or a maximum in rem |
| QuickAdd | Adding something by its title alone | One: a plus, a field on a single line, and a button that shows while the field is in use. It can have a second button, for opening a field beneath the line, or a Select for a choice that belongs with the title, which is as quiet as the field until hovered | Use it when more than one value is needed |
| CompletionRing | Completing a task or subtask | Normal (22 px) and small (18 px); open, done, and disabled for a cancelled task | Use it for settings or selection |
| ColourPicker | Choosing an area's colour | One: eight swatches with their names, the chosen one ticked | Use it for anything but an area |
| ShortcutKeys | Showing keys to press | One | |
| Menu, MenuItem, MenuDivider | The actions for one thing, such as the ⋯ at the end of a row of the page tree | One: an IconButton, the ⋯ unless another icon is given, that opens a list of items on `--raised` with the shadow, a 1 px `--line` border and 12 px corners, at least 13 rem wide. An item is an optional icon and a label, with 8 × 12 px padding; Danger items, for Delete, are in `--danger`; a disabled item is at half strength. A divider is a 1 px `--line` rule between groups | Use it for a page's main action, for choosing a value (that's a Select), or for fewer than two actions |

A Menu follows the menu button pattern. Its button is named for what it acts on, such as Actions for Weekly review, and says whether the menu is open. The menu opens just below the button, level with its left edge, or above the button when there isn't room below, and is kept inside the window. When there is room for it on neither side, in a short window or with large text, it goes over the button, as low as it can without leaving the window, so that its last item is in view; only a menu taller than the window scrolls. Enter, Space or Down on the button opens it on the first item, and Up on the last. Up and Down move between items, wrapping; Home and End go to the first and last; Enter or Space chooses; Escape or Tab closes it with focus back on the button, which takes it before the menu goes, so that a button in a row that shows its buttons only while the row has focus is still there to take it. A disabled item can be reached but not chosen. A click outside the menu closes it, and that click does nothing else. Choosing an item closes the menu, returns focus to the button and runs the item's action. The item under the pointer or with focus is on `--accent-soft`, with the 2 px outline for focus; in forced colours it's outlined in the system's highlight colour instead. Menus are for actions; the slash menu and link picker in documents are separate lists that leave focus in the text.

In code, every control takes extra attributes, such as `id`, `maxlength` and `aria-*`, and event handlers. A control inside a Field takes its id from the field, and is described by the field's hint and error, without being told to. CompletionRing only ever shows the task's real status: a click asks for a change, and the ring fills when the task is done.

### Page

| Component | Use it for | Notes |
| --- | --- | --- |
| Page | Every page | Draws the margin and the line. Wide, for a board or a calendar. Given a navigation and a name for the screen, the margin holds it, is resizable, and keeps its width; below 900 px the navigation is a drawer, modal while open, and a field in it that uses Escape says so with a `DrawerKeys` so that the drawer stays open |
| PageHeader | The top of every page | Title (the only `h1`), summary (a page's holds its Areas, how it is saved and its width button), breadcrumbs, margin content, and an area's marker. A title that can be edited is a field that reads as a heading, with a ring on the line if it's a task's |
| MarginDate | The day a page is about | Goes in PageHeader's margin. A large day number, then the weekday and month |
| MarginTime | When something happened | Goes in MarginRow's margin. The date above the time |
| Section | Each part of a page | Heading above, with an optional count; or in the margin, for Settings |
| MarginList and MarginRow | A list where each item has a time | Margin text, an optional ring, content, actions, and something opened beneath. Actions show on hover and focus, and always on touch. Compact, for a list that isn't the page's main one |
| MarginTree | A tree of items in the margin, such as pages or an Area's pages | Rows with a chevron, title and actions; markers on the line for the open item; keys follow the ARIA tree pattern: Up and Down, Right to expand or move to the first child, Left to collapse or move to the parent, Home, End and Enter to open. Draws only the rows in view; each row's list item, and the spacers for rows not drawn, has `role="none"`, so only items are in the tree. Remembers what is collapsed, unless forced open while it is filtered. An item can carry a note after its title, be marked chosen, and have room kept for an icon so titles line up. Given a move, an item can be dragged onto another, or onto a line beneath the tree for the top level |
| FocusKeeper | A list of rows that can be taken away while the user is in one, such as the Areas in the sidebar | Wraps the list and takes no part in its layout. When the row that has focus goes, focus moves to the next row, or else the previous one, or else a fallback such as the list's heading link. A list that draws only the rows in view, such as MarginTree, does this itself |
| VirtualList | A list that can be long | Draws only the rows in view. Rows must be much the same height, or the list can lose its place |
| ChoiceButton | One of a few things to choose between, such as the templates a new page can start from | A full-width button on `--surface` with a 1 px `--line` border and the usual corners, holding the choice's name at the control weight and, beneath it, a line in `--muted` at the small size saying what it is for. Hover is as a Button's. Laid out in a grid of columns at least 13 rem wide | Use it for an action that isn't a choice between a few, or for a long list |
| AreaMarker | Naming an area | A 9 px square with 3 px corners, always with the area's name |

### Documents

**A new page.** It has no title yet, so its title field is empty and shows Untitled as its placeholder in `--muted`, and everywhere else its title is shown, it reads Untitled. Clearing a title makes the page untitled again. The cursor is in the title when a page is made from the tree or an Area's page menu. Beneath the page's text, while the page has no content, a hint, Start writing, or start from a template, in `--muted`, and a grid of ChoiceButtons, one for each template: Note, Reference, Meeting, Journal and Decision, each with a line saying what it is for. They come after the text in the keyboard order, so Tab from the title goes through the width button and the text before the templates. Choosing a template fills the page and puts the cursor in it; choosing Note only puts the cursor in the page. Typing in the page ends the offer, for good: it doesn't come back when what was typed is deleted. A page doesn't show or change the template it started from.

A page's content is a document, edited in place with no toolbar. It reads as prose: lines at most 70 characters, blocks 12 px apart, headings 24 px below what comes before them.

- **Text and headings.** Body text at the body size. Three heading levels, at the sizes in Type; the page title is the only `h1`, so a document's heading 1 is an `h2` in code, and so on down.
- **Lists.** Bulleted and numbered lists indent 24 px. A checklist puts its box where the bullet would be; a ticked item's text is `--muted` and struck through.
- **Quotes.** A 3 px `--line` rule on the left, the text in `--muted`.
- **Callouts.** A note a reader shouldn't miss: on `--accent-soft`, with a 3 px `--accent` rule on the left and 8 px corners. It holds any blocks.
- **Code.** Inline code on `--accent-soft` with marker corners. A code block is on `--sidebar`, with a `--line` border, and wraps long lines rather than widen the page.
- **Dividers and links.** A divider is a 1 px `--line` rule with 24 px above and below. Links are `--accent` and underlined.
- **Typing.** Markdown shortcuts make each block and mark: `#`, `##` or `###` and a space for a heading, `-` or `*` for a bulleted list, `1.` for a numbered one, `[ ]` for a checklist, `>` for a quote, three backticks for a code block, `---` for a divider; `**bold**`, `*italic*`, `~~struck~~`, backticks for code and `[text](https://…)` for a link. A callout has no shortcut: it's in the slash menu.
- **Web links.** A click puts the cursor in a link's text, to edit it. Ctrl+click opens it in the system's browser, as does Alt+Enter with the cursor in it. Hovering it shows its address and both ways to open it.
- **Links to pages and Areas.** Typing `[[` or `@` opens the link picker, a list like the slash menu, of pages and Areas whose titles hold what's typed, each with Page or Area beside it in the supporting style; after `[[` a whole title can be typed, spaces and all. A link shows its target's current title on `--accent-soft` in `--accent-strong`, with marker corners, so it reads as Avysen's rather than the web's. A link whose target is archived says so after its title, in `--muted`; a deleted one is struck through, and one whose target is gone says Missing page or Missing area. A click, or Enter with the link selected, opens it.
- **The slash menu.** Typing / at the start of a line or after a space opens a list of the blocks, filtered as more is typed, on `--raised` with the shadow and 12 px corners. The text keeps focus: up and down choose, Enter or Tab inserts, Escape closes. The chosen item is on `--accent` in `--on-accent`. When nothing matches, the list says No blocks match.
- **Images and files.** Paste or drop an image or a file into a page, or choose one with Image or file in the slash menu. An image is as wide as the text at most, never stretched, with the usual corners. Any other file is its name as a link, in a frame like an embed's: a click, or Enter with it selected, downloads it. Selected, either has a 2 px `--accent` outline. A file over 100 MB is refused before it's sent, with a toast that says so; one that can't be stored says so too, and nothing is inserted.
- **Pasting.** Pasted text keeps its headings, lists, links, tables and bold, italic and struck text, and nothing else: no fonts, colours or sizes from where it came from. Pasted images become attachments, shown after the pasted text once stored. A link whose address can't be used becomes plain text, and blocks nested more deeply than a page allows are moved out, so their text is always kept.
- **Tables.** Simple tables: rows and columns of cells, an optional header row, nothing merged. Table, in the slash menu, makes three rows of three with a header row. Cells have a 1 px `--line` border and 4 × 8 px padding; header cells are on `--sidebar` at the control weight. Selected cells are on `--accent-soft`. A table wider than the text scrolls sideways in its own box, so the page never widens. Tab moves to the next cell. In a table, the slash menu lists its actions first, each with its keys beside it: Alt+Shift with ↓ or ↑ adds a row below or above, with → or ← a column right or left; Alt+Shift+Backspace deletes the row and Alt+Shift+Delete the column. Header row and Delete table are in the menu only. Pasted alignment is kept and drawn by the app's styles.
- **Exporting.** Export to Markdown…, in the ⋯ Menu of a page's row in the tree, opens the system's folder chooser titled Choose a folder to export to. A toast says where the file went, with its path; without the desktop app, it goes to the data folder and the toast says so. A folder that can't be written to says so in a toast.
- **Tasks in a page.** A task embed is the task's own row, live: its ring completes it with the usual Undo toast, its title opens it, and a change anywhere shows at once. A task list embed is a task list with its settings above it: a line in `--muted` at the small size saying what it shows, such as Open tasks in Home and its sub-areas, and a quiet Settings button that shows the area, sub-areas, status, due and priority as selects. This page's area is the Area the page is opened from, or all the page's Areas when it is opened from Pages, and the line says which, such as Open tasks in Home and its sub-areas or Open tasks in Home and Work and their sub-areas; on a page in none, the list says so and how to add it to an Area, from the Area's Add pages or by choosing an area in Settings. Both sit in the editor's embed frame, a 1 px `--line` border with the usual corners, and their rows have a 100 px margin of their own (`--margin-width-embed`) for dates, with no line. Create task here, in the slash menu, asks for a title in the New task dialog, makes the task in the Area the page is opened from, or, from Pages, in the one chosen in an Area select the dialog then has (the page's Areas, the first chosen), and embeds it; Task list embeds a list of the page's area's open tasks. A task that's deleted or in the trash leaves its embed saying so, and undoing text in the page never undoes a task.

### Messages

| Component | Use it for | Notes |
| --- | --- | --- |
| Message | Something the user must know or decide, in place | Warning or error. An error is announced at once |
| EmptyState | A list with nothing in it | Says what will appear there |
| Dialog | A short task that must be finished or dismissed first | Escape closes it, and the rest of the app can't be reached until then. It is never taller than the window: a list inside it, such as the pages Move to… offers, gives up height first and scrolls on its own, so the buttons beneath it stay in view, and anything else that doesn't fit scrolls in the dialog. In a window under 30 em high, which large text makes of 640 × 480, it has less padding to leave more room to what's inside. Not for confirmations: use Message where the question arises |
| Toast | What just happened, with Undo | One at a time, for 8 seconds. It comes last in the keyboard order; when it goes, whether it was used, dismissed or timed out, focus goes back to where it came from if it would otherwise fall to the page |

### Window

The desktop app's window has no system title bar ([0025](docs/decisions/0025-frameless-main-window.md)), so the page draws the controls and says what moves the window. In a plain browser there is no window to control, and none of this is drawn.

- **Controls.** Minimise, Maximise (Restore while the window is maximised) and Close are quiet IconButtons, 30 px, at the top right of the content, inset 4 px from the top and 8 px from the right so the window's resize border doesn't take their clicks. Each has an accessible name and a tooltip, and they can be reached by keyboard, after the sidebar and before the page. Close hides the window to the tray. They are inert while a dialog is open.
- **Drag regions.** The top of the sidebar, beside the app's name, and a 36 px strip across the top of the content (`--window-strip`) move the window; double-clicking them maximises or restores it. They carry the `drag-region` class, which also stops text in them from being selected. The strip lies over the top of the page's padding, so it takes up no room of its own, and the page scrolls out beneath it.
- **Nothing to click under one.** A drag region ignores the pointer and the stacking order, so nothing the user must click, focus by pointer or select goes under one, at any size down to 640 × 480 and in the rail. The buttons sit beside the strip, not inside it. Anything laid over the top of the window, such as a dialog, a menu, a toast, the error bar or a rail label, carries the `no-drag` class; a test fails for a fixed overlay that doesn't. A new screen starts its content below the strip.

### Starting up and going wrong

The splash and "Avysen stopped" pages are in `shell/static`. They load before the app can, so they use the system font and their own copy of the colours, in `shell.css`. Everything else that can go wrong uses the components above, or looks like them: the bar for an error the app can't recover from, the dialog for a lost connection, and the Error and Not found pages.

## Motion

Only in answer to an action, 150 ms or less, and none when the system asks for reduced motion.

## Accessibility

WCAG 2.2 AA in both themes: 4.5:1 for text, 3:1 for controls and focus, a 2 px focus outline with a 2 px offset, and usable in forced colours and at 200% text size.

## Words

Plain verbs and sentence case. A button says what it does, and the toast says the same thing afterwards. An error says what happened and what to do. An empty screen says what will appear there.
