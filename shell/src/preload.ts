// The preload for the shell's error window: the only two actions it offers, and nothing else.
import { contextBridge, ipcRenderer } from 'electron';
import { channels } from './channels.ts';

contextBridge.exposeInMainWorld('avysen', {
  restart: (): void => ipcRenderer.send(channels.restart),
  openLogs: (): void => ipcRenderer.send(channels.openLogs),
});
