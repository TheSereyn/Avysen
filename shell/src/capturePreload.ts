// The preload for the quick capture window: the page can close the window, and nothing else.
import { contextBridge, ipcRenderer } from 'electron';
import { channels } from './channels.ts';

contextBridge.exposeInMainWorld('avysen', {
  closeCapture: (): void => ipcRenderer.send(channels.closeCapture),
});
