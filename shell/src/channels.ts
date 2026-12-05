/** IPC channels between the windows' preloads and the main process. */
export const channels = {
  restart: 'avysen:restart',
  openLogs: 'avysen:open-logs',
  closeCapture: 'avysen:close-capture',
  captureReady: 'avysen:capture-ready',
} as const;
