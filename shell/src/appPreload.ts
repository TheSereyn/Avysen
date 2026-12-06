// The preload for the app window: the system's file chooser, which a page can't open with a real
// path, and nothing else (decision 0016).
import { contextBridge, ipcRenderer } from 'electron';
import { channels } from './channels.ts';

contextBridge.exposeInMainWorld('avysen', {
  /** Opens the folder chooser; resolves to the chosen folder's path, or null if cancelled. */
  chooseFolder: (): Promise<string | null> => ipcRenderer.invoke(channels.chooseFolder) as Promise<string | null>,
});
