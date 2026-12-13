# 0025: A frameless main window with app-drawn controls

- Status: Accepted
- Date: 2026-12-13
- Issue: #189

## Context

The main window has the system's title bar and frame, which spends a row at the top of every screen and doesn't follow the app's light and dark themes. The splash and quick capture windows are already frameless (`frame: false`). The main window should fill its whole area with the app, with its own minimise, maximise and close buttons, on the platforms Avysen ships for: KDE Plasma on Wayland, from the Flatpak, and Windows 11 and 10 on x64 and arm64.

The shell must stay small: it owns windows and has no application logic ([0001](0001-desktop-process-model.md)). The page and the shell already talk about their own window through a preload, not the control channel ([0015](0015-quick-capture-window.md)). The security rules must not move: sandboxed renderer, context isolation on, Node integration off, minimal preload, strict Content Security Policy.

This record is based on Electron 45's documentation and type definitions, and on a prototype run under a virtual display with no window manager. The prototype showed that the controls' messages reach the main process only from the app window, that the state messages reach the page, that `app-region` is supported unprefixed and with the `-webkit-` prefix, that close still hides to the tray, and that the window title still follows the page. A window manager is needed to see a window maximise, minimise, snap or resize, and a compositor to see shadows and corners, so those behaviours are listed under "To confirm" and must be checked on KDE Plasma (Wayland) and Windows before the work is released.

## Decision

**The main window is created with `frame: false`**, keeping its 640 × 480 minimum, `thickFrame` at its default (`true`), `hasShadow` and `roundedCorners` at their defaults, and no `transparent`. Windows needs `thickFrame` for resizing from its edges, window animations, the shadow and snapping to screen edges, and a transparent window can't be maximised by double-click or snapped. The error window keeps its frame; the splash and quick capture windows are unchanged.

**The controls are drawn by the page**, in the app's style, as ordinary buttons. A button asks the shell to act on the app window, and the shell tells the page how the window is. The window's title is still set from the page's title, so the taskbar and window switcher keep showing it.

**Drag regions.**

- The top of the sidebar and a strip across the top of the content are `app-region: drag` (shared CSS classes, never inline styles). Dragging them moves the window. Double-clicking them is expected to maximise or restore it (see "To confirm").
- A drag region ignores all pointer events, so nothing the user must click, focus by pointer or select may lie under one. The controls sit beside the drag regions, not inside them. Anything that must sit inside one, such as a button, is `app-region: no-drag`.
- Drag regions ignore stacking order: Chromium takes them from layout, not from what is drawn on top. A dialog, menu, popover, tooltip or toast that overlaps a drag region must be `app-region: no-drag` as well. Nothing interactive is placed against a window edge, where the window's resize border takes the clicks; the controls are inset from the top and right edges.
- Text in a drag region has `user-select: none`, so dragging doesn't select it.
- This holds at every window size down to 640 × 480 and in the narrow rail.
- The system's own right-click menu on a drag region is left as it is (on Windows it offers Restore, Move, Size, Minimize, Maximize and Close, which also help keyboard users).

**The preload gains five members**, on the app window's preload only (`shell/src/appPreload.ts`), next to `chooseFolder` and `chooseBackup`. Nothing else is added, and the other windows' preloads are unchanged.

```ts
type WindowState = { maximized: boolean; focused: boolean };

avysen.minimizeWindow(): void;
avysen.toggleMaximizeWindow(): void;          // maximises, or restores if maximised
avysen.closeWindow(): void;                   // hides to the tray, as closing does today
avysen.getWindowState(): Promise<WindowState>;
avysen.onWindowState(listener: (state: WindowState) => void): () => void; // returns an unsubscribe function
```

| Member | IPC channel | Kind | Direction |
| --- | --- | --- | --- |
| `minimizeWindow` | `avysen:window-minimize` | `send` | page to shell |
| `toggleMaximizeWindow` | `avysen:window-toggle-maximize` | `send` | page to shell |
| `closeWindow` | `avysen:window-close` | `send` | page to shell |
| `getWindowState` | `avysen:window-get-state` | `invoke`, resolves to a `WindowState` | page to shell |
| `onWindowState` | `avysen:window-state` | `send` with a `WindowState` | shell to page |

- **Who may call.** The main process accepts the three commands and `getWindowState` only from the app window's own contents, as it does for the choosers. From any other sender the commands do nothing and `getWindowState` resolves to `{ maximized: false, focused: false }`.
- **What they do.** `avysen:window-minimize` minimises the window. `avysen:window-toggle-maximize` maximises it, or restores it if it is maximised. `avysen:window-close` closes the window, which the shell turns into hiding it to the tray, with the one-off tray notice, exactly as Alt+F4 and the tray do today. Closing never quits.
- **State.** `maximized` is `BrowserWindow.isMaximized()` and `focused` is `isFocused()`. The shell sends `avysen:window-state` after the window's `maximize`, `unmaximize`, `focus` and `blur` events, with nothing else in it. The page reads `getWindowState()` once when it loads, and again if its connection to the host is restored, so it never relies on having seen an event. Nothing else about the window is exposed; position and size are not.
- **The preload's side.** The function behind `onWindowState` registers its own handler and hands the listener only the state, never the event object, which carries the sender. It reads each field as `=== true`, so a malformed message can only turn a flag off. The returned function removes the handler. Nothing is exposed as a raw `ipcRenderer`.
- **No control channel.** These are between a page and its own window, like `captureReady` and `closeCapture`, so they don't use the host's standard input and output, and the control channel's message types are unchanged.
- **Using them from Blazor.** Components call the commands through JS interop (`avysen.minimizeWindow` and the others). Subscribing needs a callback into .NET, so the layout uses a small UI interop helper (`DotNetObjectReference`), which is one of the helpers [0003](0003-javascript-islands.md) allows. It holds no logic of its own.

**Unchanged.** `sandbox`, `contextIsolation` and `nodeIntegration: false` stay as they are. The Content Security Policy is unchanged: the drag regions and the controls need only CSS classes. No new package is added.

## What each platform gives

Expected from Electron's documentation, and still to be confirmed on real systems (see below).

**Windows 10 and 11, x64 and arm64.** With `thickFrame` on, a frameless window still resizes from every edge and corner, has a shadow, animates, snaps by dragging to an edge or corner, and responds to Win with the arrow keys. Windows 11 rounds its corners (Electron applies `roundedCorners` on build 22000 and later; Windows 10 has square corners). A double-click on a drag region is handled by Windows as a title bar double-click and maximises or restores. The taskbar and window switcher use the window's title.

**KDE Plasma on Wayland, from the Flatpak.** The window asks for no decorations from the compositor. Chromium draws a shadow and a wider resize border for frameless windows on Wayland (`hasShadow` turned off removes both; we leave it on). The compositor's own features do not depend on a title bar: moving by Alt-drag and the keyboard, tiling to screen edges and Meta with the arrows, and Alt+F3 for the window menu.

## What we accept losing

- **Windows 11 snap layouts on hovering over maximise.** The flyout appears only for a button the system knows as the maximise button, which a button drawn in the page isn't. Snapping by dragging to an edge, and Win with the arrows, still work. The alternative, `titleBarStyle: 'hidden'` with `titleBarOverlay`, keeps the flyout but gives system-drawn buttons whose colours the shell must set from the theme, reserves a corner the page can't use, and looks different on each platform. We choose the same look everywhere. If losing the flyout proves unacceptable, a new record can adopt the overlay on Windows.
- **The system's title bar menu.** The window menu opened by right-clicking a title bar on KDE is gone; its keyboard routes remain. Right-clicking a drag region shows what the toolkit offers, which is not the compositor's menu.
- **The system's controls and their look.** The buttons follow the app's theme, not the desktop's. Their behaviour is ours to keep correct: accessible names, tooltips, keyboard access, and Restore while maximised are the page's job (#190).
- **Rounded corners on Windows 10**, which draws a frameless window with square corners, and on a Linux desktop that draws no client-side shadow or corners.
- **Minimised state on Wayland.** Wayland has no readable minimised state, so the shell doesn't report one. Neither does the page need it.

## To confirm

None of this has been seen running on the target systems. Before the frameless window is released, check each item on KDE Plasma (Wayland) from the Flatpak and on Windows x64, and Windows arm64 where it differs. If a Windows or KDE item fails, change the decision with a new record.

Both platforms

- Moving the window by dragging the top of the sidebar and the content strip, and that nothing under those strips can be clicked, from 640 × 480 up, in the rail and with the sidebar open.
- Double-clicking a drag region maximises, and double-clicking again restores.
- Resizing from every edge and corner, with the controls' inset enough that the resize border doesn't take clicks meant for them.
- Maximise shows the window's contents filling the screen with nothing cut off or beyond the work area and the taskbar or panel respected, and Restore returns the previous size and position.
- Minimise and restoring from the taskbar or panel, and the tray's Open Avysen bringing a minimised or hidden window back.
- Close hides to the tray and the first-time notice shows once.
- The `maximize`, `unmaximize`, `focus` and `blur` events arrive, and `maximized` and `focused` are right after each of: the button, double-click, a keyboard shortcut and snapping.
- A dialog, menu or toast near the top is clickable and doesn't move the window.
- The window's title in the taskbar or switcher changes with the page.
- Light and dark, with the window focused and not.

Windows

- Snapping to screen edges by dragging, and Win with the arrow keys, including from a maximised window, and `maximized` after each.
- Windows 11: the shadow, the rounded corners, and that the snap layouts flyout does not appear over the drawn maximise button. Windows 10: the square corners and the shadow.
- Alt+Space shows the system menu, and Move and Size work from the keyboard.
- Right-clicking a drag region: what shows, and that it works.
- Clicking in the pixels along the window's edge reaches the resize border and not the page.

KDE Plasma (Wayland), from the Flatpak

- A shadow and resize border show, and the corners look right; no second decoration is added by KWin.
- Meta with the arrows, dragging to a screen edge to tile, and Alt-drag to move and Alt with the right button to resize.
- Alt+F3 and Alt+Space show the window menu.
- Minimise through the button hides the window and the panel and tray bring it back.
- Whether a double-click on a drag region maximises it, which Electron's documentation doesn't promise on Linux. Drag regions ignore pointer events, so the page can't handle the double-click itself; if it doesn't work, the decision needs revisiting.
- What right-clicking a drag region shows.
- The window gets its keyboard focus, and `focused` follows it, when clicked from another window.

## Consequences

- The next work item (#190) builds exactly this preload surface, the layout's drag regions and controls, the interop helper, the shell's handlers and their unit tests, and describes the controls and drag regions in DESIGN.md. Its shell unit tests check who may call and what the state messages hold, and the Playwright smoke test checks that the controls and the state reach the page. It is tested on all platforms.
- A window manager is needed to see maximise and minimise act, which the Dev Container's virtual display doesn't have, so the Playwright test can check that the messages reach the shell and that the state events reach the page, not that the compositor then moves the window.
- A component that opens over the top of the window must be `no-drag` where it overlaps a drag region, and a new screen must not put an interactive element under one. This becomes part of the window's design rules.
- The control channel, the data format and the Content Security Policy don't change. `docs/architecture.md` describes the new preload surface.
