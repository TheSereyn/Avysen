/** IPC channels between the error window's preload and the main process. */
export const channels = {
  restart: 'avysen:restart',
  openLogs: 'avysen:open-logs',
} as const;
