// The preload for the quick capture window: the page can say it's ready for typing and close the
// window, and nothing else.
import { contextBridge, ipcRenderer } from 'electron';
import { channels } from './channels.ts';

contextBridge.exposeInMainWorld('avysen', {
  captureReady: (): void => ipcRenderer.send(channels.captureReady),
  closeCapture: (): void => ipcRenderer.send(channels.closeCapture),
});
