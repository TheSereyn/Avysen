# 0015: The quick capture window and its shortcut

- Status: Accepted
- Date: 2026-12-05
- Issue: #27

## Context

Quick capture must open from the tray, an in-app shortcut, a configurable global shortcut (Ctrl+Alt+Space by default) and `avysen --capture`, and be ready for typing within 0.5 s. The shell owns windows and shortcuts but holds no data and never touches the database. The capture itself is application logic and belongs to the host. The shortcut is the user's setting, and settings live in the database. So the shell has to learn the shortcut from the host, and the capture page has to tell the shell when it's done.

## Decision

- **The capture page.** The capture window is a shell window that loads the host page `/capture`, with a layout of its own: one field. Enter saves the text to the Inbox through `CaptureService`, then empties the field. Escape empties it without saving. Either way, the page then asks the shell to hide the window.
- **Opening fast.** The shell creates the window hidden, on top of other windows and outside the taskbar, as soon as the app window has rendered. Opening it is then only showing and focusing it. Closing it only hides it.
- **Talking to the shell from the page.** The capture window's own preload exposes two functions, which the page calls through Blazor's JS interop with no script file of its own:
  - `avysen.captureReady()`, called once Blazor has made the page interactive. The shell shows the window only after that, because a first paint comes before interactivity, and an Enter typed in between would do nothing.
  - `avysen.closeCapture()`, called when the page is done.
  The main process accepts these only from the capture window, as it does for the error window's two actions. They are between a page and its own window, so they don't go over the control channel.
- **One new control message, `captureShortcut`, from the host to the shell.** It carries the shortcut as an Electron accelerator, such as `{"type":"captureShortcut","accelerator":"Control+Alt+Space"}`. The host sends it straight after `ready` and again whenever the setting changes.
  - The shell registers the accelerator as a global shortcut, replacing the previous one.
  - It also matches it in the app window's key events, so the in-app shortcut works where global registration doesn't.
  - If registration fails, the shell shows one notification for that shortcut, pointing to Settings and `avysen --capture`. It doesn't report back to the host, which keeps the channel to one new message.
- **The setting.** The shortcut is the setting `capture.shortcut`, kept in the database and changed on the Settings screen by pressing the keys.
  - Valid shortcuts are Ctrl, Alt or Super, optionally with Shift, plus a letter, digit, function key or Space.
  - Keys are recorded by their position (`KeyboardEvent.code`), and the shell matches them the same way.
- **Starting points.**
  - A second launch with `--capture` opens quick capture in the running copy.
  - A first launch with `--capture` starts Avysen with the app window left in the tray and opens quick capture once the host is ready.
  - The tray menu gains Quick capture.
- **Wayland.** On Linux the shell turns on Chromium's `GlobalShortcutsPortal` feature, so the global shortcut is registered through the desktop's GlobalShortcuts portal under Wayland.

## Consequences

- **Speed.** Once the app is running, opening quick capture doesn't wait for a page load or a new circuit. The window and its circuit are already there, at the cost of a second, idle circuit while the app runs.
- **Live Inbox.** A capture saved in the capture window reaches an open Inbox in the app window through `InboxChanges`, a singleton shared by every circuit.
- **Fallback.** Where the global shortcut can't be registered, quick capture is still reachable from the tray, the in-app shortcut and a desktop shortcut running `avysen --capture`.
- **Tests.**
  - The shell's smoke test opens quick capture with the in-app shortcut and with `avysen --capture`, both on a running copy and on a first launch.
  - The global shortcut itself can't be pressed from a test, so it's on the release checklist: KDE Plasma (Wayland) and Windows.
- **The control channel** now has three message types: `ready` and `captureShortcut` from the host, and `quit` from the shell.
