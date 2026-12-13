// The preload for the app window: the system's file chooser, which a page can't open with a real
// path (decision 0016), and the window's own controls (decision 0025). Nothing else.
import { contextBridge, ipcRenderer } from 'electron';
import { channels } from './channels.ts';
import { toWindowState, type WindowState } from './windowControls.ts';

contextBridge.exposeInMainWorld('avysen', {
  /**
   * Opens the folder chooser, for backups or an export; resolves to the chosen folder's path, or null if cancelled.
   * Only a purpose crosses over, never words to show.
   */
  chooseFolder: (purpose?: 'backups' | 'export'): Promise<string | null> =>
    ipcRenderer.invoke(channels.chooseFolder, purpose === 'export' ? 'export' : 'backups') as Promise<string | null>,
  /** Opens the file chooser for a backup archive; resolves to its path, or null if cancelled. */
  chooseBackup: (): Promise<string | null> => ipcRenderer.invoke(channels.chooseBackup) as Promise<string | null>,
  minimizeWindow: (): void => ipcRenderer.send(channels.windowMinimize),
  /** Maximises the window, or restores it if it is maximised. */
  toggleMaximizeWindow: (): void => ipcRenderer.send(channels.windowToggleMaximize),
  /** Hides the window to the tray, as closing it does. */
  closeWindow: (): void => ipcRenderer.send(channels.windowClose),
  getWindowState: async (): Promise<WindowState> => toWindowState(await ipcRenderer.invoke(channels.windowGetState)),
  /** Calls the listener with the window's state whenever it may have changed; returns a function that stops it. */
  onWindowState: (listener: (state: WindowState) => void): (() => void) => {
    // The listener gets only the state, never the event, which carries the sender.
    const handler = (_event: unknown, message: unknown): void => listener(toWindowState(message));
    ipcRenderer.on(channels.windowState, handler);
    return () => void ipcRenderer.removeListener(channels.windowState, handler);
  },
});
