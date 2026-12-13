// The app window's own controls: the page draws the buttons, and these are what the main process does for them
// (decision 0025). Nothing here imports Electron, so it can be tested with stand-ins.

/** What the page may know about its window. Position and size are not part of it. */
export type WindowState = { maximized: boolean; focused: boolean };

/** The parts of a BrowserWindow that the controls use. */
export interface ControlledWindow {
  readonly webContents: object;
  isDestroyed(): boolean;
  isMaximized(): boolean;
  isFocused(): boolean;
  minimize(): void;
  maximize(): void;
  unmaximize(): void;
  close(): void;
}

/** A window that reports when its state may have changed, and that can be sent the state. */
export interface TrackedWindow extends ControlledWindow {
  on(event: 'maximize' | 'unmaximize' | 'focus' | 'blur', listener: () => void): unknown;
  readonly webContents: { send(channel: string, state: WindowState): void; isDestroyed(): boolean };
}

/** What a sender that isn't the app window is told: nothing is maximised, nothing has focus. */
export const unknownState: WindowState = { maximized: false, focused: false };

/** The events after which the page is told how its window is. */
export const stateEvents = ['maximize', 'unmaximize', 'focus', 'blur'] as const;

/** True only for the contents of the app window itself. */
export function isAppWindow(sender: unknown, window: ControlledWindow | undefined): window is ControlledWindow {
  return window !== undefined && !window.isDestroyed() && sender === window.webContents;
}

export function windowState(window: ControlledWindow): WindowState {
  return { maximized: window.isMaximized(), focused: window.isFocused() };
}

/** The state for `getWindowState`: the window's own for the app window's contents, and otherwise the unknown state. */
export function appWindowState(sender: unknown, window: ControlledWindow | undefined): WindowState {
  return isAppWindow(sender, window) ? windowState(window) : { ...unknownState };
}

export function minimizeAppWindow(sender: unknown, window: ControlledWindow | undefined): void {
  if (isAppWindow(sender, window)) {
    window.minimize();
  }
}

/** Maximises the window, or restores it if it is maximised. */
export function toggleMaximizeAppWindow(sender: unknown, window: ControlledWindow | undefined): void {
  if (!isAppWindow(sender, window)) {
    return;
  }

  if (window.isMaximized()) {
    window.unmaximize();
  } else {
    window.maximize();
  }
}

/** Closes the window, which the shell turns into hiding it to the tray. */
export function closeAppWindow(sender: unknown, window: ControlledWindow | undefined): void {
  if (isAppWindow(sender, window)) {
    window.close();
  }
}

/** Sends the window's state to its page after each event that can change it, and nothing else. */
export function trackWindowState(window: TrackedWindow, channel: string): void {
  for (const event of stateEvents) {
    window.on(event, () => {
      if (!window.isDestroyed() && !window.webContents.isDestroyed()) {
        window.webContents.send(channel, windowState(window));
      }
    });
  }
}

/** What the preload hands the page: a message's flags, each on only if it is exactly true. */
export function toWindowState(message: unknown): WindowState {
  const flags = typeof message === 'object' && message !== null ? (message as Record<string, unknown>) : {};
  return { maximized: flags['maximized'] === true, focused: flags['focused'] === true };
}
